using System.Text.Json.Serialization;

namespace AgroForm.Business.Contracts
{
    /// <summary>
    /// Precipitación acumulada de un día local (America/Argentina/Buenos_Aires).
    /// </summary>
    public class PrecipitacionDiariaDto
    {
        public DateTime Fecha { get; set; } // medianoche fecha local
        public decimal Milimetros { get; set; }
    }

    // ============================================================
    // Open-Meteo Response Models
    // ============================================================

    public class OpenMeteoResponse
    {
        public double? Latitude { get; set; }
        public double? Longitude { get; set; }
        [JsonPropertyName("generationtime_ms")]
        public double? GenerationTimeMs { get; set; }
        [JsonPropertyName("utc_offset_seconds")]
        public int? UtcOffsetSeconds { get; set; }
        public string? Timezone { get; set; }
        [JsonPropertyName("timezone_abbreviation")]
        public string? TimezoneAbbreviation { get; set; }
        public double? Elevation { get; set; }
        [JsonPropertyName("current_units")]
        public object? CurrentUnits { get; set; }
        public OpenMeteoCurrent? Current { get; set; }
        [JsonPropertyName("daily_units")]
        public object? DailyUnits { get; set; }
        public OpenMeteoDaily? Daily { get; set; }
        [JsonPropertyName("hourly_units")]
        public object? HourlyUnits { get; set; }
        public OpenMeteoHourly? Hourly { get; set; }
    }

    public class OpenMeteoCurrent
    {
        public string? Time { get; set; }
        public int? Interval { get; set; }
        [JsonPropertyName("temperature_2m")]
        public double? Temperature2m { get; set; }
        [JsonPropertyName("relative_humidity_2m")]
        public double? RelativeHumidity2m { get; set; }
        [JsonPropertyName("apparent_temperature")]
        public double? ApparentTemperature { get; set; }
        public double? Precipitation { get; set; }
        [JsonPropertyName("weather_code")]
        public int? WeatherCode { get; set; }
    }

    public class OpenMeteoDaily
    {
        public List<string>? Time { get; set; }
        [JsonPropertyName("temperature_2m_max")]
        public List<double>? Temperature2mMax { get; set; }
        [JsonPropertyName("temperature_2m_min")]
        public List<double>? Temperature2mMin { get; set; }
        [JsonPropertyName("temperature_2m_mean")]
        public List<double>? Temperature2mMean { get; set; }
        [JsonPropertyName("precipitation_sum")]
        public List<double>? PrecipitationSum { get; set; }
        [JsonPropertyName("precipitation_probability_max")]
        public List<double>? PrecipitationProbabilityMax { get; set; }
        [JsonPropertyName("wind_speed_10m_max")]
        public List<double>? WindSpeed10mMax { get; set; }
    }

    public class OpenMeteoHourly
    {
        public List<string>? Time { get; set; }
        [JsonPropertyName("temperature_2m")]
        public List<double?>? Temperature2m { get; set; }
        [JsonPropertyName("relative_humidity_2m")]
        public List<double?>? RelativeHumidity2m { get; set; }
        [JsonPropertyName("wind_speed_10m")]
        public List<double?>? WindSpeed10m { get; set; }
    }
}
