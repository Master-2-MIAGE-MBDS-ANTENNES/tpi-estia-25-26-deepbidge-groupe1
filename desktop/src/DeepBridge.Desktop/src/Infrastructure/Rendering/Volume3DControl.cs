using System;
using System.Numerics;
using System.Linq;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Input;
using Avalonia.OpenGL;
using Avalonia.OpenGL.Controls;
using Avalonia.Rendering;
using DeepBridge.Dicom.Volume;

namespace DeepBridge.Desktop.Infrastructure.Rendering;

public class Volume3DControl : OpenGlControlBase, ICustomHitTest
{
    private const int GlPoints = 0;
    private const int GlBlend = 0x0BE2;
    private const int GlSrcAlpha = 0x0302;
    private const int GlOneMinusSrcAlpha = 0x0303;

    public bool HitTest(Point point) => true;

    public static readonly StyledProperty<VolumePointCloud?> PointCloudProperty =
        AvaloniaProperty.Register<Volume3DControl, VolumePointCloud?>(nameof(PointCloud));
    public static readonly StyledProperty<float> HuCenterProperty =
        AvaloniaProperty.Register<Volume3DControl, float>(nameof(HuCenter), 300f);
    public static readonly StyledProperty<float> HuWidthProperty =
        AvaloniaProperty.Register<Volume3DControl, float>(nameof(HuWidth), 700f);
    public static readonly StyledProperty<float> VoxelOpacityProperty =
        AvaloniaProperty.Register<Volume3DControl, float>(nameof(VoxelOpacity), 0.72f);
    public static readonly StyledProperty<float> PointSizeProperty =
        AvaloniaProperty.Register<Volume3DControl, float>(nameof(PointSize), 5f);
    public static readonly StyledProperty<int> PaletteProperty =
        AvaloniaProperty.Register<Volume3DControl, int>(nameof(Palette), 0);
    public static readonly StyledProperty<float> MinimumSliceProperty =
        AvaloniaProperty.Register<Volume3DControl, float>(nameof(MinimumSlice), 0f);
    public static readonly StyledProperty<float> MaximumSliceProperty =
        AvaloniaProperty.Register<Volume3DControl, float>(nameof(MaximumSlice), 100000f);
    public static readonly StyledProperty<bool> PlaneEnabledProperty =
        AvaloniaProperty.Register<Volume3DControl, bool>(nameof(PlaneEnabled));
    public static readonly StyledProperty<float> PlaneAzimuthProperty =
        AvaloniaProperty.Register<Volume3DControl, float>(nameof(PlaneAzimuth));
    public static readonly StyledProperty<float> PlaneElevationProperty =
        AvaloniaProperty.Register<Volume3DControl, float>(nameof(PlaneElevation));
    public static readonly StyledProperty<float> PlaneOffsetMmProperty =
        AvaloniaProperty.Register<Volume3DControl, float>(nameof(PlaneOffsetMm));
    public static readonly StyledProperty<bool> PlaneFlippedProperty =
        AvaloniaProperty.Register<Volume3DControl, bool>(nameof(PlaneFlipped));
    public static readonly StyledProperty<int> CameraResetVersionProperty =
        AvaloniaProperty.Register<Volume3DControl, int>(nameof(CameraResetVersion));
    public static readonly StyledProperty<bool> ShowCarotidOverlayProperty =
        AvaloniaProperty.Register<Volume3DControl, bool>(nameof(ShowCarotidOverlay), true);

    public VolumePointCloud? PointCloud { get => GetValue(PointCloudProperty); set => SetValue(PointCloudProperty, value); }
    public float HuCenter { get => GetValue(HuCenterProperty); set => SetValue(HuCenterProperty, value); }
    public float HuWidth { get => GetValue(HuWidthProperty); set => SetValue(HuWidthProperty, value); }
    public float VoxelOpacity { get => GetValue(VoxelOpacityProperty); set => SetValue(VoxelOpacityProperty, value); }
    public float PointSize { get => GetValue(PointSizeProperty); set => SetValue(PointSizeProperty, value); }
    public int Palette { get => GetValue(PaletteProperty); set => SetValue(PaletteProperty, value); }
    public float MinimumSlice { get => GetValue(MinimumSliceProperty); set => SetValue(MinimumSliceProperty, value); }
    public float MaximumSlice { get => GetValue(MaximumSliceProperty); set => SetValue(MaximumSliceProperty, value); }
    public bool PlaneEnabled { get => GetValue(PlaneEnabledProperty); set => SetValue(PlaneEnabledProperty, value); }
    public float PlaneAzimuth { get => GetValue(PlaneAzimuthProperty); set => SetValue(PlaneAzimuthProperty, value); }
    public float PlaneElevation { get => GetValue(PlaneElevationProperty); set => SetValue(PlaneElevationProperty, value); }
    public float PlaneOffsetMm { get => GetValue(PlaneOffsetMmProperty); set => SetValue(PlaneOffsetMmProperty, value); }
    public bool PlaneFlipped { get => GetValue(PlaneFlippedProperty); set => SetValue(PlaneFlippedProperty, value); }
    public int CameraResetVersion { get => GetValue(CameraResetVersionProperty); set => SetValue(CameraResetVersionProperty, value); }
    public bool ShowCarotidOverlay { get => GetValue(ShowCarotidOverlayProperty); set => SetValue(ShowCarotidOverlayProperty, value); }

    private int _program;
    private int _positionBuffer;
    private int _huBuffer;
    private int _sliceBuffer;
    private int _carotidPositionBuffer;
    private int _carotidHuBuffer;
    private int _carotidSliceBuffer;
    private int _planePositionBuffer;
    private int _planeHuBuffer;
    private int _planeSliceBuffer;
    private int _pointCount;
    private int _carotidPointCount;
    private readonly int[] _uniforms = new int[16];
    private VolumePointCloud? _pendingUpload;
    private VolumePointCloud? _uploadedCloud;

    private float _yaw = 0.6f;
    private float _pitch = 0.35f;
    private float _distance = 2.2f;
    private Vector3 _target;
    private Vector3 _sliceOrderDirection = Vector3.UnitY;
    private readonly List<(int Start, int Count)> _sliceDrawRanges = [];
    private Point? _lastPointerPosition;
    private bool _isPanning;
    private GlBlendFuncDelegate? _blendFunc;

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate void GlBlendFuncDelegate(int sourceFactor, int destinationFactor);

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
        }
        else if (change.Property == CameraResetVersionProperty)
        {
            ResetCamera();
        }
        RequestNextFrameRendering();
    }

    protected override void OnOpenGlInit(GlInterface gl)
    {
        base.OnOpenGlInit(gl);
        IntPtr blendFunction = gl.GetProcAddress("glBlendFunc");
        if (blendFunction != IntPtr.Zero)
        {
            _blendFunc = Marshal.GetDelegateForFunctionPointer<GlBlendFuncDelegate>(blendFunction);
        }

        const string vertexShaderSource = """
            attribute vec3 aPosition;
            attribute float aHu;
            attribute float aSlice;
            uniform mat4 uModel;
            uniform mat4 uView;
            uniform mat4 uProjection;
            uniform float uPointSize;
            uniform float uMinSlice;
            uniform float uMaxSlice;
            uniform float uPlaneEnabled;
            uniform float uPlaneX;
            uniform float uPlaneY;
            uniform float uPlaneZ;
            uniform float uPlaneOffset;
            varying float vHu;
            varying float vVisible;
            void main()
            {
                vec4 clip = uProjection * uView * uModel * vec4(aPosition, 1.0);
                gl_Position = clip;
                gl_PointSize = clamp(uPointSize / max(0.55, clip.w * 0.45), 1.0, 18.0);
                float inRange = step(uMinSlice, aSlice) * step(aSlice, uMaxSlice);
                float planeDistance = dot(aPosition, vec3(uPlaneX, uPlaneY, uPlaneZ)) + uPlaneOffset;
                float inPlane = (1.0 - uPlaneEnabled) + uPlaneEnabled * step(0.0, planeDistance);
                vVisible = inRange * inPlane;
                vHu = aHu;
            }
            """;
        const string fragmentShaderSource = """
            precision mediump float;
            varying float vHu;
            varying float vVisible;
            uniform float uHuCenter;
            uniform float uHuWidth;
            uniform float uOpacity;
            uniform float uPalette;
            uniform float uOverlay;
            vec3 palette(float t)
            {
                if (uPalette < 0.5) {
                    return mix(vec3(0.22, 0.13, 0.10), vec3(1.0, 0.94, 0.75), t);
                }
                if (uPalette < 1.5) {
                    return vec3(t);
                }
                if (uPalette < 2.5) {
                    return mix(vec3(0.03, 0.06, 0.12), vec3(1.0, 0.30, 0.08), t);
                }
                return vec3(smoothstep(0.0, 0.5, t), smoothstep(0.2, 0.8, t), 1.0 - t);
            }
            void main()
            {
                if (vVisible < 0.5) discard;
                vec2 p = gl_PointCoord * 2.0 - 1.0;
                float radius2 = dot(p, p);
                if (radius2 > 1.0) discard;
                float sphere = 0.42 + 0.58 * sqrt(max(0.0, 1.0 - radius2));
                float edge = 1.0 - smoothstep(0.72, 1.0, radius2);
                if (uOverlay > 0.5) {
                    gl_FragColor = vec4(vec3(0.05, 0.95, 1.0) * sphere, 0.92 * edge);
                    return;
                }
                float low = uHuCenter - uHuWidth * 0.5;
                float t = smoothstep(low, low + max(1.0, uHuWidth), vHu);
                if (t < 0.01) discard;

                // At the slider endpoint, opacity means a genuinely opaque exterior surface.
                // Below it, keep the HU-weighted volumetric transparency.
                float alpha = uOpacity >= 0.995
                    ? edge
                    : t * uOpacity * edge;
                if (alpha < 0.01) discard;
                gl_FragColor = vec4(palette(t) * sphere, alpha);
            }
            """;

        int vertexShader = Compile(gl, GlConsts.GL_VERTEX_SHADER, vertexShaderSource, "vertex");
        int fragmentShader = Compile(gl, GlConsts.GL_FRAGMENT_SHADER, fragmentShaderSource, "fragment");
        _program = gl.CreateProgram();
        gl.AttachShader(_program, vertexShader);
        gl.AttachShader(_program, fragmentShader);
        gl.BindAttribLocationString(_program, 0, "aPosition");
        gl.BindAttribLocationString(_program, 1, "aHu");
        gl.BindAttribLocationString(_program, 2, "aSlice");
        var linkError = gl.LinkProgramAndGetError(_program);
        if (linkError is not null)
        {
            throw new InvalidOperationException($"3D shader link failed: {linkError}");
        }

        string[] names = ["uModel", "uView", "uProjection", "uPointSize", "uMinSlice", "uMaxSlice",
            "uPlaneEnabled", "uPlaneX", "uPlaneY", "uPlaneZ", "uPlaneOffset", "uHuCenter",
            "uHuWidth", "uOpacity", "uPalette", "uOverlay"];
        for (int i = 0; i < names.Length; i++)
        {
            _uniforms[i] = gl.GetUniformLocationString(_program, names[i]);
        }

        _positionBuffer = gl.GenBuffer();
        _huBuffer = gl.GenBuffer();
        _sliceBuffer = gl.GenBuffer();
        _carotidPositionBuffer = gl.GenBuffer();
        _carotidHuBuffer = gl.GenBuffer();
        _carotidSliceBuffer = gl.GenBuffer();
        _planePositionBuffer = gl.GenBuffer();
        _planeHuBuffer = gl.GenBuffer();
        _planeSliceBuffer = gl.GenBuffer();
    }

    protected override unsafe void OnOpenGlRender(GlInterface gl, int fb)
    {
        gl.Viewport(0, 0, Math.Max(1, (int)Bounds.Width), Math.Max(1, (int)Bounds.Height));
        gl.ClearColor(0.025f, 0.03f, 0.045f, 1f);
        gl.Clear(GlConsts.GL_COLOR_BUFFER_BIT | GlConsts.GL_DEPTH_BUFFER_BIT);
        gl.Enable(GlConsts.GL_DEPTH_TEST);
        if (_blendFunc is not null)
        {
            gl.Enable(GlBlend);
            _blendFunc(GlSrcAlpha, GlOneMinusSrcAlpha);
        }

        if (_pendingUpload is not null)
        {
            Upload(gl, _pendingUpload);
            _uploadedCloud = _pendingUpload;
            _pendingUpload = null;
        }
        if (_pointCount == 0)
        {
            return;
        }

        gl.UseProgram(_program);
        var orbit = new Vector3(
            _distance * MathF.Cos(_pitch) * MathF.Sin(_yaw),
            _distance * MathF.Sin(_pitch),
            _distance * MathF.Cos(_pitch) * MathF.Cos(_yaw));
        var eye = _target + orbit;
        var view = Matrix4x4.CreateLookAt(eye, _target, Vector3.UnitY);
        float aspect = Bounds.Width > 0 && Bounds.Height > 0 ? (float)(Bounds.Width / Bounds.Height) : 1f;
        var projection = Matrix4x4.CreatePerspectiveFieldOfView(MathF.PI / 4f, aspect, 0.05f, 20f);
        SetUniformMatrix(gl, _uniforms[0], Matrix4x4.Identity);
        SetUniformMatrix(gl, _uniforms[1], view);
        SetUniformMatrix(gl, _uniforms[2], projection);

        float radiansAzimuth = PlaneAzimuth * MathF.PI / 180f;
        float radiansElevation = PlaneElevation * MathF.PI / 180f;
        float sign = PlaneFlipped ? -1f : 1f;
        var normal = sign * new Vector3(
            MathF.Cos(radiansElevation) * MathF.Sin(radiansAzimuth),
            MathF.Sin(radiansElevation),
            MathF.Cos(radiansElevation) * MathF.Cos(radiansAzimuth));
        float scale = _uploadedCloud?.Transform.MillimetresPerRenderUnit ?? 1f;
        gl.Uniform1f(_uniforms[3], PointSize);
        gl.Uniform1f(_uniforms[4], MinimumSlice);
        gl.Uniform1f(_uniforms[5], MaximumSlice);
        gl.Uniform1f(_uniforms[6], PlaneEnabled ? 1f : 0f);
        gl.Uniform1f(_uniforms[7], normal.X);
        gl.Uniform1f(_uniforms[8], normal.Y);
        gl.Uniform1f(_uniforms[9], normal.Z);
        gl.Uniform1f(_uniforms[10], sign * PlaneOffsetMm / Math.Max(1f, scale));
        gl.Uniform1f(_uniforms[11], HuCenter);
        gl.Uniform1f(_uniforms[12], Math.Max(1f, HuWidth));
        gl.Uniform1f(_uniforms[13], Math.Clamp(VoxelOpacity, 0f, 1f));
        gl.Uniform1f(_uniforms[14], Palette);
        gl.Uniform1f(_uniforms[15], 0f);

        BindAttributes(gl, _positionBuffer, _huBuffer, _sliceBuffer);
        bool opaqueSurface = VoxelOpacity >= 0.995f;
        if (opaqueSurface)
        {
            // A fully opaque model behaves like a real exterior object: the nearest fragment
            // wins through the Z-buffer, independently of the horizon or DICOM traversal order.
            gl.DepthMask(1);
            gl.DrawArrays(GlPoints, 0, (IntPtr)_pointCount);
        }
        else
        {
            gl.DepthMask(0);
            DrawAnatomyBackToFront(gl, orbit);
            gl.DepthMask(1);
        }

        // The clinical overlay and editing plane remain visible even in opaque-surface mode.
        if (opaqueSurface && ((ShowCarotidOverlay && _carotidPointCount > 0) || PlaneEnabled))
        {
            gl.Clear(GlConsts.GL_DEPTH_BUFFER_BIT);
        }

        if (ShowCarotidOverlay && _carotidPointCount > 0)
        {
            gl.Uniform1f(_uniforms[3], PointSize + 2f);
            gl.Uniform1f(_uniforms[15], 1f);
            BindAttributes(gl, _carotidPositionBuffer, _carotidHuBuffer, _carotidSliceBuffer);
            gl.DrawArrays(GlPoints, 0, (IntPtr)_carotidPointCount);
        }

        if (PlaneEnabled)
        {
            DrawPlaneIndicator(gl, normal, sign * PlaneOffsetMm / Math.Max(1f, scale));
        }

        if (_blendFunc is not null)
        {
            gl.Disable(GlBlend);
        }
    }

    private void DrawAnatomyBackToFront(GlInterface gl, Vector3 orbit)
    {
        if (_sliceDrawRanges.Count <= 1)
        {
            gl.DrawArrays(GlPoints, 0, (IntPtr)_pointCount);
            return;
        }

        // Points are contiguous by source slice. When increasing slice indices move towards the
        // camera, their existing order is far-to-near; from the opposite side it must be reversed.
        bool drawAscending = Vector3.Dot(_sliceOrderDirection, orbit) >= 0f;
        if (drawAscending)
        {
            foreach (var range in _sliceDrawRanges)
            {
                gl.DrawArrays(GlPoints, range.Start, (IntPtr)range.Count);
            }
        }
        else
        {
            for (int index = _sliceDrawRanges.Count - 1; index >= 0; index--)
            {
                var range = _sliceDrawRanges[index];
                gl.DrawArrays(GlPoints, range.Start, (IntPtr)range.Count);
            }
        }
    }

    private void BuildSliceDrawRanges(VolumePointCloud cloud)
    {
        _sliceDrawRanges.Clear();
        if (cloud.PointCount == 0)
        {
            _sliceOrderDirection = Vector3.UnitY;
            return;
        }

        int start = 0;
        float currentSlice = cloud.SliceCoordinates[0];
        for (int index = 1; index < cloud.PointCount; index++)
        {
            if (cloud.SliceCoordinates[index] == currentSlice)
            {
                continue;
            }

            _sliceDrawRanges.Add((start, index - start));
            start = index;
            currentSlice = cloud.SliceCoordinates[index];
        }
        _sliceDrawRanges.Add((start, cloud.PointCount - start));

        if (_sliceDrawRanges.Count < 2)
        {
            _sliceOrderDirection = Vector3.UnitY;
            return;
        }

        int firstPoint = _sliceDrawRanges[0].Start * 3;
        int lastPoint = _sliceDrawRanges[^1].Start * 3;
        var direction = new Vector3(
            cloud.Positions[lastPoint] - cloud.Positions[firstPoint],
            cloud.Positions[lastPoint + 1] - cloud.Positions[firstPoint + 1],
            cloud.Positions[lastPoint + 2] - cloud.Positions[firstPoint + 2]);
        _sliceOrderDirection = direction.LengthSquared() > 0.000001f
            ? Vector3.Normalize(direction)
            : Vector3.UnitY;
    }

    private unsafe void DrawPlaneIndicator(GlInterface gl, Vector3 normal, float offset)
    {
        Vector3 reference = MathF.Abs(normal.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitX;
        Vector3 axisU = Vector3.Normalize(Vector3.Cross(normal, reference));
        Vector3 axisV = Vector3.Normalize(Vector3.Cross(normal, axisU));
        Vector3 centre = -offset * normal;
        var positions = new List<float>();
        const int steps = 32;
        const float half = 0.62f;
        for (int i = 0; i <= steps; i++)
        {
            float t = -half + (2f * half * i / steps);
            Add(centre + axisU * t + axisV * -half);
            Add(centre + axisU * t + axisV * half);
            Add(centre + axisV * t + axisU * -half);
            Add(centre + axisV * t + axisU * half);
        }

        int count = positions.Count / 3;
        UploadBuffer(gl, _planePositionBuffer, positions.ToArray());
        UploadBuffer(gl, _planeHuBuffer, Enumerable.Repeat(1000f, count).ToArray());
        UploadBuffer(gl, _planeSliceBuffer, new float[count]);
        gl.Uniform1f(_uniforms[3], 2.5f);
        gl.Uniform1f(_uniforms[4], -100000f);
        gl.Uniform1f(_uniforms[5], 100000f);
        gl.Uniform1f(_uniforms[6], 0f);
        gl.Uniform1f(_uniforms[15], 1f);
        BindAttributes(gl, _planePositionBuffer, _planeHuBuffer, _planeSliceBuffer);
        gl.DrawArrays(GlPoints, 0, (IntPtr)count);

        void Add(Vector3 point)
        {
            positions.Add(point.X);
            positions.Add(point.Y);
            positions.Add(point.Z);
        }
    }

    private static int Compile(GlInterface gl, int type, string source, string label)
    {
        int shader = gl.CreateShader(type);
        var error = gl.CompileShaderAndGetError(shader, source);
        if (error is not null)
        {
            throw new InvalidOperationException($"3D {label} shader compilation failed: {error}");
        }

        return shader;
    }

    private static void BindAttributes(GlInterface gl, int positions, int hu, int slices)
    {
        gl.BindBuffer(GlConsts.GL_ARRAY_BUFFER, positions);
        gl.VertexAttribPointer(0, 3, GlConsts.GL_FLOAT, 0, 0, IntPtr.Zero);
        gl.EnableVertexAttribArray(0);
        gl.BindBuffer(GlConsts.GL_ARRAY_BUFFER, hu);
        gl.VertexAttribPointer(1, 1, GlConsts.GL_FLOAT, 0, 0, IntPtr.Zero);
        gl.EnableVertexAttribArray(1);
        gl.BindBuffer(GlConsts.GL_ARRAY_BUFFER, slices);
        gl.VertexAttribPointer(2, 1, GlConsts.GL_FLOAT, 0, 0, IntPtr.Zero);
        gl.EnableVertexAttribArray(2);
    }

    private unsafe void Upload(GlInterface gl, VolumePointCloud cloud)
    {
        _pointCount = cloud.PointCount;
        _carotidPointCount = cloud.CarotidPointCount;
        BuildSliceDrawRanges(cloud);
        UploadBuffer(gl, _positionBuffer, cloud.Positions);
        UploadBuffer(gl, _huBuffer, cloud.HounsfieldValues);
        UploadBuffer(gl, _sliceBuffer, cloud.SliceCoordinates);
        UploadBuffer(gl, _carotidPositionBuffer, cloud.CarotidPositions);
        UploadBuffer(gl, _carotidSliceBuffer, cloud.CarotidSliceCoordinates);
        UploadBuffer(gl, _carotidHuBuffer, Enumerable.Repeat(1000f, cloud.CarotidPointCount).ToArray());
    }

    private static unsafe void UploadBuffer(GlInterface gl, int buffer, float[] values)
    {
        if (values.Length == 0)
        {
            return;
        }

        fixed (float* pointer = values)
        {
            gl.BindBuffer(GlConsts.GL_ARRAY_BUFFER, buffer);
            gl.BufferData(GlConsts.GL_ARRAY_BUFFER, (IntPtr)(values.Length * sizeof(float)), (IntPtr)pointer, GlConsts.GL_STATIC_DRAW);
        }
    }

    protected override void OnOpenGlDeinit(GlInterface gl)
    {
        foreach (int buffer in new[] { _positionBuffer, _huBuffer, _sliceBuffer, _carotidPositionBuffer, _carotidHuBuffer, _carotidSliceBuffer,
            _planePositionBuffer, _planeHuBuffer, _planeSliceBuffer })
        {
            if (buffer != 0)
            {
                gl.DeleteBuffer(buffer);
            }
        }

        if (_program != 0)
        {
            gl.DeleteProgram(_program);
        }

        base.OnOpenGlDeinit(gl);
    }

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
        var properties = e.GetCurrentPoint(this).Properties;
        _isPanning = properties.IsMiddleButtonPressed || e.KeyModifiers.HasFlag(KeyModifiers.Shift);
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
        if (_isPanning)
        {
            var forward = Vector3.Normalize(_target - (_target + new Vector3(
                _distance * MathF.Cos(_pitch) * MathF.Sin(_yaw),
                _distance * MathF.Sin(_pitch),
                _distance * MathF.Cos(_pitch) * MathF.Cos(_yaw))));
            var right = Vector3.Normalize(Vector3.Cross(forward, Vector3.UnitY));
            var up = Vector3.Normalize(Vector3.Cross(right, forward));
            float scale = _distance * 0.0015f;
            _target += right * (float)-delta.X * scale + up * (float)delta.Y * scale;
        }
        else
        {
            _yaw -= (float)delta.X * 0.01f;
            _pitch = Math.Clamp(_pitch + (float)delta.Y * 0.01f, -1.5f, 1.5f);
        }
        RequestNextFrameRendering();
    }

    private void OnPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        _lastPointerPosition = null;
        _isPanning = false;
        e.Pointer.Capture(null);
    }

    private void OnPointerWheelChanged(object? sender, PointerWheelEventArgs e)
    {
        _distance = Math.Clamp(_distance - (float)e.Delta.Y * 0.2f, 0.5f, 8f);
        RequestNextFrameRendering();
    }

    private void ResetCamera()
    {
        _yaw = 0.6f;
        _pitch = 0.35f;
        _distance = 2.2f;
        _target = Vector3.Zero;
        RequestNextFrameRendering();
    }
}
