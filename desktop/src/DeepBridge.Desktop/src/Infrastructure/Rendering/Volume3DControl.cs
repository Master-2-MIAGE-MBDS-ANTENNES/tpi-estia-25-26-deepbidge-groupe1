using System;
using System.Numerics;
using Avalonia;
using Avalonia.Input;
using Avalonia.OpenGL;
using Avalonia.OpenGL.Controls;
using Avalonia.Rendering;
using DeepBridge.Dicom.Volume;

namespace DeepBridge.Desktop.Infrastructure.Rendering;

// OpenGL rendering of the point cloud built by VolumePointCloudBuilder.
// Uses Avalonia.OpenGL, already in the base Avalonia package: no extra dependency.
//
// ICustomHitTest is what makes the orbit camera reachable at all: hit testing follows the
// geometry a control draws into the Avalonia scene, and this one draws straight to a GL
// surface. Without it the control is a hole -- every drag and wheel event falls through it.
public class Volume3DControl : OpenGlControlBase, ICustomHitTest
{
    private const int GlPoints = 0;

    // Only consulted for points already inside the control's bounds.
    public bool HitTest(Point point) => true;

    public static readonly StyledProperty<VolumePointCloud?> PointCloudProperty =
        AvaloniaProperty.Register<Volume3DControl, VolumePointCloud?>(nameof(PointCloud));

    public VolumePointCloud? PointCloud
    {
        get => GetValue(PointCloudProperty);
        set => SetValue(PointCloudProperty, value);
    }

    private int _program;
    private int _positionBuffer;
    private int _intensityBuffer;
    private int _pointCount;
    private int _modelLocation;
    private int _viewLocation;
    private int _projectionLocation;

    private VolumePointCloud? _pendingUpload;
    private float _yaw = 0.6f;
    private float _pitch = 0.35f;
    private float _distance = 2.2f;
    private Point? _lastPointerPosition;

    public Volume3DControl()
    {
        PointerPressed += OnPointerPressed;
        PointerMoved += OnPointerMoved;
        PointerReleased += OnPointerReleased;
        PointerWheelChanged += OnPointerWheelChanged;
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == PointCloudProperty)
        {
            _pendingUpload = change.GetNewValue<VolumePointCloud?>();
            RequestNextFrameRendering();
        }
    }

    protected override void OnOpenGlInit(GlInterface gl)
    {
        base.OnOpenGlInit(gl);

        const string vertexShaderSource = """
            attribute vec3 aPosition;
            attribute float aIntensity;
            uniform mat4 uModel;
            uniform mat4 uView;
            uniform mat4 uProjection;
            varying float vIntensity;
            void main()
            {
                gl_Position = uProjection * uView * uModel * vec4(aPosition, 1.0);
                gl_PointSize = 2.5;
                vIntensity = aIntensity;
            }
            """;

        const string fragmentShaderSource = """
            precision mediump float;
            varying float vIntensity;
            void main()
            {
                gl_FragColor = vec4(vIntensity, vIntensity, vIntensity, 1.0);
            }
            """;

        int vertexShader = gl.CreateShader(GlConsts.GL_VERTEX_SHADER);
        var vertexError = gl.CompileShaderAndGetError(vertexShader, vertexShaderSource);
        if (vertexError is not null)
        {
            throw new InvalidOperationException($"3D vertex shader compilation failed: {vertexError}");
        }

        int fragmentShader = gl.CreateShader(GlConsts.GL_FRAGMENT_SHADER);
        var fragmentError = gl.CompileShaderAndGetError(fragmentShader, fragmentShaderSource);
        if (fragmentError is not null)
        {
            throw new InvalidOperationException($"3D fragment shader compilation failed: {fragmentError}");
        }

        _program = gl.CreateProgram();
        gl.AttachShader(_program, vertexShader);
        gl.AttachShader(_program, fragmentShader);
        gl.BindAttribLocationString(_program, 0, "aPosition");
        gl.BindAttribLocationString(_program, 1, "aIntensity");
        var linkError = gl.LinkProgramAndGetError(_program);
        if (linkError is not null)
        {
            throw new InvalidOperationException($"3D shader link failed: {linkError}");
        }

        _modelLocation = gl.GetUniformLocationString(_program, "uModel");
        _viewLocation = gl.GetUniformLocationString(_program, "uView");
        _projectionLocation = gl.GetUniformLocationString(_program, "uProjection");

        _positionBuffer = gl.GenBuffer();
        _intensityBuffer = gl.GenBuffer();
    }

    protected override unsafe void OnOpenGlRender(GlInterface gl, int fb)
    {
        gl.Viewport(0, 0, Math.Max(1, (int)Bounds.Width), Math.Max(1, (int)Bounds.Height));
        gl.ClearColor(0.05f, 0.05f, 0.08f, 1f);
        gl.Clear(GlConsts.GL_COLOR_BUFFER_BIT | GlConsts.GL_DEPTH_BUFFER_BIT);
        gl.Enable(GlConsts.GL_DEPTH_TEST);

        if (_pendingUpload is not null)
        {
            UploadPointCloud(gl, _pendingUpload);
            _pendingUpload = null;
        }

        if (_pointCount == 0)
        {
            return;
        }

        gl.UseProgram(_program);

        var model = Matrix4x4.Identity;
        var eye = new Vector3(
            _distance * MathF.Cos(_pitch) * MathF.Sin(_yaw),
            _distance * MathF.Sin(_pitch),
            _distance * MathF.Cos(_pitch) * MathF.Cos(_yaw));
        var view = Matrix4x4.CreateLookAt(eye, Vector3.Zero, Vector3.UnitY);
        float aspect = Bounds.Width > 0 && Bounds.Height > 0 ? (float)(Bounds.Width / Bounds.Height) : 1f;
        var projection = Matrix4x4.CreatePerspectiveFieldOfView(MathF.PI / 4f, aspect, 0.05f, 20f);

        SetUniformMatrix(gl, _modelLocation, model);
        SetUniformMatrix(gl, _viewLocation, view);
        SetUniformMatrix(gl, _projectionLocation, projection);

        gl.BindBuffer(GlConsts.GL_ARRAY_BUFFER, _positionBuffer);
        gl.VertexAttribPointer(0, 3, GlConsts.GL_FLOAT, 0, 0, IntPtr.Zero);
        gl.EnableVertexAttribArray(0);

        gl.BindBuffer(GlConsts.GL_ARRAY_BUFFER, _intensityBuffer);
        gl.VertexAttribPointer(1, 1, GlConsts.GL_FLOAT, 0, 0, IntPtr.Zero);
        gl.EnableVertexAttribArray(1);

        gl.DrawArrays(GlPoints, 0, (IntPtr)_pointCount);
    }

    protected override void OnOpenGlDeinit(GlInterface gl)
    {
        if (_positionBuffer != 0)
        {
            gl.DeleteBuffer(_positionBuffer);
        }

        if (_intensityBuffer != 0)
        {
            gl.DeleteBuffer(_intensityBuffer);
        }

        if (_program != 0)
        {
            gl.DeleteProgram(_program);
        }

        base.OnOpenGlDeinit(gl);
    }

    private unsafe void UploadPointCloud(GlInterface gl, VolumePointCloud cloud)
    {
        _pointCount = cloud.PointCount;
        if (_pointCount == 0)
        {
            return;
        }

        fixed (float* positions = cloud.Positions)
        {
            gl.BindBuffer(GlConsts.GL_ARRAY_BUFFER, _positionBuffer);
            gl.BufferData(GlConsts.GL_ARRAY_BUFFER, (IntPtr)(cloud.Positions.Length * sizeof(float)), (IntPtr)positions, GlConsts.GL_STATIC_DRAW);
        }

        fixed (float* intensities = cloud.Intensities)
        {
            gl.BindBuffer(GlConsts.GL_ARRAY_BUFFER, _intensityBuffer);
            gl.BufferData(GlConsts.GL_ARRAY_BUFFER, (IntPtr)(cloud.Intensities.Length * sizeof(float)), (IntPtr)intensities, GlConsts.GL_STATIC_DRAW);
        }
    }

    // Matrix4x4 is row-vector (v * M); GLSL here is column-vector (M * v), so GL must see the
    // transpose. Writing the rows into a column-major upload does exactly that -- transpose
    // MUST stay false: GLES 2.0 rejects transpose=true outright (INVALID_VALUE, uniform unset).
    private static unsafe void SetUniformMatrix(GlInterface gl, int location, Matrix4x4 matrix)
    {
        float* values = stackalloc float[16];
        values[0] = matrix.M11; values[1] = matrix.M12; values[2] = matrix.M13; values[3] = matrix.M14;
        values[4] = matrix.M21; values[5] = matrix.M22; values[6] = matrix.M23; values[7] = matrix.M24;
        values[8] = matrix.M31; values[9] = matrix.M32; values[10] = matrix.M33; values[11] = matrix.M34;
        values[12] = matrix.M41; values[13] = matrix.M42; values[14] = matrix.M43; values[15] = matrix.M44;
        gl.UniformMatrix4fv(location, 1, false, values);
    }

    private void OnPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        _lastPointerPosition = e.GetPosition(this);
        e.Pointer.Capture(this);
    }

    private void OnPointerMoved(object? sender, PointerEventArgs e)
    {
        if (_lastPointerPosition is not { } last)
        {
            return;
        }

        var current = e.GetPosition(this);
        var delta = current - last;
        _lastPointerPosition = current;

        _yaw -= (float)delta.X * 0.01f;
        _pitch = Math.Clamp(_pitch + (float)delta.Y * 0.01f, -1.5f, 1.5f);
        RequestNextFrameRendering();
    }

    private void OnPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        _lastPointerPosition = null;
        e.Pointer.Capture(null);
    }

    private void OnPointerWheelChanged(object? sender, PointerWheelEventArgs e)
    {
        _distance = Math.Clamp(_distance - (float)e.Delta.Y * 0.2f, 0.5f, 8f);
        RequestNextFrameRendering();
    }
}
