using System;
using System.Net.Http;
using DeepBridge.Desktop.Infrastructure.Api.Generated;

namespace DeepBridge.Desktop.Infrastructure.Api;

public static class StenosisApi
{
    public const string BaseUrlVariable = "DEEPBRIDGE_API_URL";

    public const string DefaultBaseUrl = "http://localhost:8000";

    // ponytail: one static client for the whole app, which has no DI container. Move to
    // IHttpClientFactory the day it gets one.
    private static readonly HttpClient Shared = new()
    {
        // Inference runs on CPU: a few dozen slices exceed the 100 s default.
        Timeout = TimeSpan.FromMinutes(5),
    };

    public static string BaseUrl =>
        Environment.GetEnvironmentVariable(BaseUrlVariable) is { Length: > 0 } url ? url : DefaultBaseUrl;

    /// <summary>Analysing without an explicit user action is only acceptable while nothing
    /// leaves the machine (docs/COMPLIANCE.md §4).</summary>
    public static bool IsLoopback => IsLoopbackUrl(BaseUrl);

    public static bool IsLoopbackUrl(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.IsLoopback;

    public static IStenosisApiClient Create() => new StenosisApiClient(Shared) { BaseUrl = BaseUrl };
}
