using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc;
using toggApp.Models;
using toggApp.Services;

namespace toggApp.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class VehicleController : ControllerBase
    {
        private readonly VehicleInfoService _vehicleInfoService;

        public VehicleController(VehicleInfoService vehicleInfoService)
        {
            _vehicleInfoService = vehicleInfoService;
        }

        [HttpGet("info/{vin}")]
        public async Task<ActionResult<VehicleInfoResponse>> GetVehicleInfo(string vin, string username, string password)
        {
            try
            {
                var vehicleInfo = await _vehicleInfoService.GetVehicleInfoAsync(vin,  username,  password);

                if (vehicleInfo == null)
                {
                    return NotFound($"Vehicle with VIN {vin} not found");
                }

                return Ok(vehicleInfo);
            }
            catch (UnauthorizedAccessException)
            {
                return Unauthorized("Unable to authenticate with vehicle service");
            }
            catch (HttpRequestException ex)
            {
                return BadRequest($"Error communicating with vehicle service: {ex.Message}");
            }
            catch (Exception ex)
            {
                return StatusCode(500, $"Internal server error: {ex.Message}");
            }
        }

        //[HttpGet("info")]
        //public async Task<ActionResult<VehicleInfoResponse>> GetVehicleInfoFromEnv()
        //{
        //    var vin = Environment.GetEnvironmentVariable("Vin");

        //    if (string.IsNullOrEmpty(vin))
        //    {
        //        return BadRequest("VIN environment variable not set");
        //    }

        //    return await GetVehicleInfo(vin);
        //}
    }
}
