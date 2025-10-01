using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using toggApp.Models;

namespace toggApp.Services
{
    public class VehicleInfoService
    {
        private readonly HttpClient _httpClient;
        private readonly TokenService _tokenService;

        public VehicleInfoService(IHttpClientFactory httpClientFactory, TokenService tokenService)
        {
            _httpClient = httpClientFactory.CreateClient();
            _tokenService = tokenService;

            _httpClient.DefaultRequestHeaders.Add("x-app-build-number", "606");
            _httpClient.DefaultRequestHeaders.Add("accept", "text/plain");
        }

        public async Task<VehicleInfoResponse?> GetVehicleInfoAsync(string vin, string username, string password, CancellationToken cancellationToken = default)
        {
            try
            {
                // Set authorization header with fresh token
                _httpClient.DefaultRequestHeaders.Authorization =
                    new AuthenticationHeaderValue("Bearer", await _tokenService.GetTokenAsync(username,password));

                var url = $"https://tva-api.togg.cloud/info/api/v1/VehicleInfo?vin={vin}";
                var response = await _httpClient.GetAsync(url, cancellationToken);

                if (response.StatusCode == HttpStatusCode.Unauthorized)
                {
                    // Force refresh token and retry once
                    await _tokenService.ForceRefreshTokenAsync();
                    _httpClient.DefaultRequestHeaders.Authorization =
                        new AuthenticationHeaderValue("Bearer", await _tokenService.GetTokenAsync(username, password));

                    response = await _httpClient.GetAsync(url, cancellationToken);
                }

                response.EnsureSuccessStatusCode();

                var json = await response.Content.ReadAsStringAsync(cancellationToken);
                return ParseVehicleInfo(json);
            }
            catch (UnauthorizedAccessException)
            {
                Console.WriteLine("Token expired, unable to refresh");
                throw;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error fetching vehicle info: {ex.Message}");
                throw;
            }
        }

        private static VehicleInfoResponse ParseVehicleInfo(string json)
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;

            var vin = root.GetProperty("vin").GetString()!;
            var telemetry = root.GetProperty("telemetry");

            var odometerValue = telemetry.GetProperty("odometerStatus")
                .GetProperty("odometerStatusContent")
                .GetProperty("odometer")
                .GetProperty("odometerValue").GetDouble();

            var batteryStateOfChargeValue = telemetry.GetProperty("battery")
                .GetProperty("content")
                .GetProperty("batteryStateOfCharge")
                .GetProperty("batteryStateOfChargeValue").GetInt32();

            var estRange = telemetry.GetProperty("vehicleRange")
                .GetProperty("content")
                .GetProperty("estRange")
                .GetProperty("range").GetInt32();

            var latitude = telemetry.GetProperty("location")
                .GetProperty("content")
                .GetProperty("latitude")
                .GetProperty("latitudeValue").GetDouble();

            var longitude = telemetry.GetProperty("location")
                .GetProperty("content")
                .GetProperty("longitude")
                .GetProperty("longitudeValue").GetDouble();

            return new VehicleInfoResponse
            {
                Vin = vin,
                OdometerValue = odometerValue,
                BatteryStateOfChargeValue = batteryStateOfChargeValue,
                EstRange = estRange,
                Latitude = latitude,
                Longitude = longitude,
                IsValidCoordinate = IsValidCoordinate(latitude, longitude)
            };
        }

        private static bool IsValidCoordinate(double lat, double lon) =>
            !double.IsNaN(lat) && !double.IsInfinity(lat) &&
            !double.IsNaN(lon) && !double.IsInfinity(lon) &&
            lat >= -90 && lat <= 90 &&
            lon >= -180 && lon <= 180;
    }
}
