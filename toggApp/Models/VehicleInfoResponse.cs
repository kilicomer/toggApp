namespace toggApp.Models
{
    public class VehicleInfoResponse
    {
        public string Vin { get; set; } = string.Empty;
        public double OdometerValue { get; set; }
        public int BatteryStateOfChargeValue { get; set; }
        public int EstRange { get; set; }
        public double Latitude { get; set; }
        public double Longitude { get; set; }
        public bool IsValidCoordinate { get; set; }
    }
}
