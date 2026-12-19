using System;
using System.Globalization;
using System.Net.Http.Headers;
using System.Text.RegularExpressions;
using MagitekMonsters.Models;

namespace MagitekMonsters.Services;

public static class ApiRetry
{
    internal static DateTimeOffset BackgroundRetryAt(DateTimeOffset now, Exception failure, int defaultSeconds = 2) =>
        now.AddSeconds(failure is ApiException { RetryAfterSeconds: { } seconds } && double.IsFinite(seconds)
            ? Math.Clamp(seconds, 1, 3600) : defaultSeconds);

    public static double? RetryDelay(ApiErrorDto? error, RetryConditionHeaderValue? header, DateTimeOffset now)
    {
        var seconds = error?.RetryAfterSeconds ?? header?.Delta?.TotalSeconds ?? (header?.Date - now)?.TotalSeconds;
        if (seconds is { } explicitSeconds && double.IsFinite(explicitSeconds)) return Math.Clamp(explicitSeconds, 0, 3600);
        if (error?.Error is not ("paradox_cooldown" or "event_cooldown")) return null;
        var match = Regex.Match(error.Message, @"\bin ([0-9]+(?:\.[0-9]+)?) seconds?\b", RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));
        return match.Success && double.TryParse(match.Groups[1].Value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var parsed)
            ? Math.Clamp(parsed, 0, 3600) : null;
    }
}
