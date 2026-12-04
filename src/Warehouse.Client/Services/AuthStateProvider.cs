using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.JSInterop;
using Warehouse.Shared;

namespace Warehouse.Client.Services;

/// <summary>
/// Estado de autenticación del cliente: guarda el token JWT en localStorage,
/// lo adjunta a las peticiones de la API y expone el usuario actual.
/// </summary>
public class AuthStateProvider : AuthenticationStateProvider
{
    private const string TokenKey = "wh_token";
    private const string UserKey = "wh_user";

    private readonly HttpClient _http;
    private readonly IJSRuntime _js;

    private static readonly AuthenticationState Anonymous =
        new(new ClaimsPrincipal(new ClaimsIdentity()));

    public UserInfo? CurrentUser { get; private set; }

    public AuthStateProvider(HttpClient http, IJSRuntime js)
    {
        _http = http;
        _js = js;
    }

    /// <summary>Carga el token guardado (si lo hay) al arrancar la app.</summary>
    public async Task InitializeAsync()
    {
        var token = await _js.InvokeAsync<string?>("localStorage.getItem", TokenKey);
        var userJson = await _js.InvokeAsync<string?>("localStorage.getItem", UserKey);
        if (string.IsNullOrWhiteSpace(token) || string.IsNullOrWhiteSpace(userJson))
            return;

        try
        {
            CurrentUser = JsonSerializer.Deserialize<UserInfo>(userJson);
            _http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }
        catch
        {
            await ClearAsync();
        }
    }

    public override Task<AuthenticationState> GetAuthenticationStateAsync() =>
        Task.FromResult(CurrentUser is null ? Anonymous : BuildState(CurrentUser));

    /// <summary>Intenta iniciar sesión. Devuelve (ok, mensajeDeError).</summary>
    public async Task<(bool Ok, string? Error)> LoginAsync(string username, string password)
    {
        HttpResponseMessage resp;
        try
        {
            resp = await _http.PostAsJsonAsync("/api/auth/login", new LoginRequest(username, password));
        }
        catch (Exception ex)
        {
            return (false, "No se pudo contactar con el servidor: " + ex.Message);
        }

        if (!resp.IsSuccessStatusCode)
        {
            string? error = null;
            try { error = (await resp.Content.ReadFromJsonAsync<ErrorDto>())?.Error; } catch { }
            return (false, error ?? "Usuario o contraseña incorrectos.");
        }

        var auth = await resp.Content.ReadFromJsonAsync<AuthResponse>();
        if (auth is null) return (false, "Respuesta de login inválida.");

        CurrentUser = auth.User;
        _http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.Token);
        await _js.InvokeVoidAsync("localStorage.setItem", TokenKey, auth.Token);
        await _js.InvokeVoidAsync("localStorage.setItem", UserKey, JsonSerializer.Serialize(auth.User));

        NotifyAuthenticationStateChanged(Task.FromResult(BuildState(auth.User)));
        return (true, null);
    }

    public async Task LogoutAsync()
    {
        await ClearAsync();
        NotifyAuthenticationStateChanged(Task.FromResult(Anonymous));
    }

    private async Task ClearAsync()
    {
        CurrentUser = null;
        _http.DefaultRequestHeaders.Authorization = null;
        await _js.InvokeVoidAsync("localStorage.removeItem", TokenKey);
        await _js.InvokeVoidAsync("localStorage.removeItem", UserKey);
    }

    private static AuthenticationState BuildState(UserInfo user)
    {
        var claims = new[]
        {
            new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new Claim(ClaimTypes.Name, user.DisplayName),
            new Claim("username", user.Username),
            new Claim(ClaimTypes.Role, user.Role.ToString()),
        };
        return new AuthenticationState(new ClaimsPrincipal(new ClaimsIdentity(claims, "jwt")));
    }

    private record ErrorDto(string? Error);
}
