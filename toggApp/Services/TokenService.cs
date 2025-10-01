using System.Text.Json;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Web;
namespace toggApp.Services
{


    public class TokenService : IDisposable
    {
        private readonly HttpClient _httpClient;
        private readonly HttpClientHandler _httpHandler;
        private readonly ILogger<TokenService>? _logger;
        private DateTime _expiresAt;
        private string? _token;
        private readonly SemaphoreSlim _semaphore = new(1, 1);
        private bool _disposed;

        private readonly string _clientId = "super-app";
        private readonly string _redirectUri = "superapp://prod/callback";
        private readonly string _username;
        private readonly string _password;

        public TokenService(IConfiguration configuration, ILogger<TokenService>? logger = null)
        {
            _logger = logger;
            //_username = Environment.GetEnvironmentVariable("Username") ?? throw new InvalidOperationException("Username environment variable must be set");
            //_password = Environment.GetEnvironmentVariable("Password") ?? throw new InvalidOperationException("Password environment variable must be set");
            _username= "info@.com";
            _password = "..";
            _httpHandler = new HttpClientHandler
            {
                AllowAutoRedirect = false,
                CookieContainer = new CookieContainer(),
                UseCookies = true
            };
            _httpClient = new HttpClient(_httpHandler);
        }

        public async Task<string> GetTokenAsync(string username,string pass)
        {
            if (_disposed) throw new ObjectDisposedException(nameof(TokenService));

            if (_token == null || DateTime.UtcNow >= _expiresAt)
            {
                await RefreshTokenAsync(username, pass);
            }

            return _token!;
        }

        public async Task ForceRefreshTokenAsync()
        {
            if (_disposed) throw new ObjectDisposedException(nameof(TokenService));

            await RefreshTokenAsync("", "");
        }

        private async Task RefreshTokenAsync(string username, string pass)
        {
            // Thread-safe token refresh
            await _semaphore.WaitAsync();
            try
            {
                // Double-check locking pattern
                if (_token != null && DateTime.UtcNow < _expiresAt)
                {
                    return;
                }

                _logger?.LogInformation("Refreshing authentication token using Authorization Code Flow...");

                // 1. PKCE üret
                var codeVerifier = GenerateCodeVerifier();
                var codeChallenge = GenerateCodeChallenge(codeVerifier);

                // 2. Auth endpoint
                var authUrl =
                    $"https://toggid.togg.cloud/auth/realms/toggid/protocol/openid-connect/auth" +
                    $"?client_id={_clientId}" +
                    $"&redirect_uri={HttpUtility.UrlEncode(_redirectUri)}" +
                    $"&response_type=code" +
                    $"&scope=openid" +
                    $"&code_challenge={codeChallenge}" +
                    $"&code_challenge_method=S256";

                var authResp = await _httpClient.GetAsync(authUrl);
                var authHtml = await authResp.Content.ReadAsStringAsync();

                var regex = new Regex("\"loginAction\":\\s*\"(https?://[^\"]+)\"");
                var match = regex.Match(authHtml);
                if (!match.Success)
                    throw new Exception("Login action URL not found in auth response");

                var loginUrl = match.Groups[1].Value.Replace("&amp;", "&");

                // 3. Kullanıcı adı/şifre POST et
                var loginData = new FormUrlEncodedContent(new[]
                {
                new KeyValuePair<string,string>("username", username),
                new KeyValuePair<string,string>("password", pass),
                new KeyValuePair<string,string>("credentialId", "")
            });

                var loginResp = await _httpClient.PostAsync(loginUrl, loginData);
                if (loginResp.StatusCode != HttpStatusCode.Redirect)
                {
                    var errorContent = await loginResp.Content.ReadAsStringAsync();
                    _logger?.LogError("Login failed. Status: {StatusCode}, Content: {Content}", loginResp.StatusCode, errorContent);
                    throw new Exception("Login başarısız!");
                }

                // 4.Redirect URL'den code al
                var location = loginResp.Headers.Location?.ToString();
                if (string.IsNullOrEmpty(location))
                    throw new Exception("No redirect location found after login");

                var query = HttpUtility.ParseQueryString(new Uri(location).Query);
                var code = query["code"];
                if (string.IsNullOrEmpty(code))
                    throw new Exception("Authorization code bulunamadı!");

                // 5. Token isteği
                var tokenReq = new FormUrlEncodedContent(new[]
                {
                new KeyValuePair<string,string>("grant_type", "authorization_code"),
                new KeyValuePair<string,string>("code", code),
                new KeyValuePair<string,string>("redirect_uri", _redirectUri),
                new KeyValuePair<string,string>("code_verifier", codeVerifier),
                new KeyValuePair<string,string>("client_id", _clientId)
            });

                var tokenResp = await _httpClient.PostAsync(
                    "https://toggid.togg.cloud/auth/realms/toggid/protocol/openid-connect/token",
                    tokenReq
                );

                if (!tokenResp.IsSuccessStatusCode)
                {
                    var errorContent = await tokenResp.Content.ReadAsStringAsync();
                    _logger?.LogError("Token request failed. Status: {StatusCode}, Content: {Content}", tokenResp.StatusCode, errorContent);
                    throw new HttpRequestException($"Token request failed: {tokenResp.StatusCode} - {errorContent}");
                }

                var content = await tokenResp.Content.ReadAsStringAsync();
                using var doc = JsonDocument.Parse(content);

                _token = doc.RootElement.GetProperty("access_token").GetString();
                var expiresIn = doc.RootElement.GetProperty("expires_in").GetInt32();
                _expiresAt = DateTime.UtcNow.AddSeconds(expiresIn - 30);

                _logger?.LogInformation("Token refreshed successfully using Authorization Code Flow. Expires at: {ExpiresAt}", _expiresAt);
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Failed to refresh authentication token");
                throw;
            }
            finally
            {
                _semaphore.Release();
            }
        }

        private static string GenerateCodeVerifier()
        {
            var bytes = new byte[32];
            RandomNumberGenerator.Fill(bytes);
            return Base64UrlEncode(bytes);
        }

        private static string GenerateCodeChallenge(string verifier)
        {
            using var sha256 = SHA256.Create();
            var bytes = sha256.ComputeHash(Encoding.UTF8.GetBytes(verifier));
            return Base64UrlEncode(bytes);
        }

        private static string Base64UrlEncode(byte[] input) =>
            Convert.ToBase64String(input)
                .TrimEnd('=')
                .Replace('+', '-')
                .Replace('/', '_');

        public void Dispose()
        {
            if (!_disposed)
            {
                _httpClient?.Dispose();
                _httpHandler?.Dispose();
                _semaphore?.Dispose();
                _disposed = true;
            }
        }
    }
}

