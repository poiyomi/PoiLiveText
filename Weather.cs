using System;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;

namespace PoiLiveText
{
    public sealed class Weather
    {
        public const int Unknown = int.MinValue;

        public volatile string Sky = "", Place = "", Problem;
        public volatile int Degrees = Unknown;

        static readonly HttpClient web = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
        string found;
        double latitude, longitude;

        void Forget(string problem)
        {
            Sky = Place = "";
            Degrees = Unknown;
            Problem = problem;
            found = null;
        }

        public async Task Read(string city, bool fahrenheit)
        {
            city = (city ?? "").Trim();
            if (city.Length == 0)
            {
                Forget(null);
                return;
            }
            try
            {
                if (found != city && !await Find(city)) return;
                string url = FormattableString.Invariant($"https://api.open-meteo.com/v1/forecast?latitude={latitude:0.###}&longitude={longitude:0.###}&current=temperature_2m,weather_code") + (fahrenheit ? "&temperature_unit=fahrenheit" : "");
                using (var json = JsonDocument.Parse(await web.GetStringAsync(url)))
                {
                    var current = json.RootElement.GetProperty("current");
                    Degrees = (int)Math.Round(current.GetProperty("temperature_2m").GetDouble());
                    Sky = Words(current.GetProperty("weather_code").GetInt32());
                }
                Problem = null;
            }
            catch { Problem = "Can't reach the weather service."; }
        }

        // "Paris, Texas" looks up Paris and takes the one whose region or country starts with Texas.
        async Task<bool> Find(string city)
        {
            var parts = city.Split(',', 2, StringSplitOptions.TrimEntries);
            using (var json = JsonDocument.Parse(await web.GetStringAsync("https://geocoding-api.open-meteo.com/v1/search?count=" + (parts.Length > 1 ? 20 : 1) + "&name=" + Uri.EscapeDataString(parts[0]))))
            {
                Func<JsonElement, string, string> word = (place, name) => place.TryGetProperty(name, out var value) ? value.GetString() ?? "" : "";
                var places = json.RootElement.TryGetProperty("results", out var results) ? results.EnumerateArray().ToList() : null;
                var match = places?.Where(place => parts.Length < 2 || new[] { "admin1", "country", "country_code" }.Any(name => word(place, name).StartsWith(parts[1], StringComparison.OrdinalIgnoreCase))).ToList();
                if (match == null || match.Count == 0)
                {
                    Forget("Can't find that city.");
                    return false;
                }
                latitude = match[0].GetProperty("latitude").GetDouble();
                longitude = match[0].GetProperty("longitude").GetDouble();
                Place = string.Join(", ", new[] { word(match[0], "name"), word(match[0], "admin1"), word(match[0], "country") }.Where(name => name.Length > 0).Distinct());
                found = city;
                return true;
            }
        }

        static string Words(int code)
        {
            if (code == 0) return "Clear";
            if (code == 1) return "Mostly clear";
            if (code == 2) return "Partly cloudy";
            if (code == 3) return "Cloudy";
            if (code <= 48) return "Fog";
            if (code <= 57) return "Drizzle";
            if (code <= 67) return "Rain";
            if (code <= 77) return "Snow";
            if (code <= 82) return "Showers";
            if (code <= 86) return "Snow showers";
            return "Thunderstorm";
        }
    }
}
