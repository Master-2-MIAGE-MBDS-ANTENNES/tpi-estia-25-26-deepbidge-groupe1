using System;
using System.Net.Http;
using DeepBridge.Desktop.Infrastructure.Api.Generated;

namespace DeepBridge.Desktop.Infrastructure.Api;

/// <summary>
/// Point d'entrée unique vers le service `backend/`. L'URL de base vient de la variable
/// d'environnement <see cref="BaseUrlVariable"/>, sinon le service local.
/// </summary>
public static class StenosisApi
{
    public const string BaseUrlVariable = "DEEPBRIDGE_API_URL";

    public const string DefaultBaseUrl = "http://localhost:8000";

    // ponytail: un HttpClient statique pour toute l'application -- elle n'a pas de conteneur
    // d'injection, et un client par fenêtre épuiserait les sockets. Passer à IHttpClientFactory
    // le jour où l'application en aura un.
    private static readonly HttpClient Shared = new()
    {
        // L'inférence tourne sur CPU, quelques dizaines de coupes dépassent les 100 s par défaut.
        Timeout = TimeSpan.FromMinutes(5),
    };

    public static string BaseUrl =>
        Environment.GetEnvironmentVariable(BaseUrlVariable) is { Length: > 0 } url ? url : DefaultBaseUrl;

    public static IStenosisApiClient Create() => new StenosisApiClient(Shared) { BaseUrl = BaseUrl };
}
