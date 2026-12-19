using System;
using System.Collections.Generic;
using System.Globalization;
using System.Web.Script.Serialization;

internal sealed class QuotaModel
{
    private static readonly DateTime UnixEpoch = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);
    private const long MinUnixSeconds = -62135596800;
    private const long MaxUnixSeconds = 253402300799;
    private const int MinutesPerDay = 1440;
    private const int MinutesPerWeek = 7 * MinutesPerDay;

    public readonly Bucket[] Windows;

    private QuotaModel(Bucket[] windows)
    {
        Windows = windows;
    }

    public QuotaModel ValidAt(long now)
    {
        Bucket[] active = Array.FindAll(Windows, b => !b.Reset.HasValue || b.Reset.Value > now);
        return active.Length == 0 ? null : active.Length == Windows.Length ? this : new QuotaModel(active);
    }

    internal sealed class Bucket
    {
        public readonly int Minutes;
        public readonly double Remaining;
        public readonly long? Reset;
        public readonly int Level;
        private readonly double used;

        internal Bucket(int minutes, double usedPercent, long? reset)
        {
            Minutes = minutes;
            used = usedPercent;
            Remaining = 100 - usedPercent;
            Reset = reset;
            Level = Remaining >= 50 ? 0 : Remaining >= 20 ? 1 : Remaining >= 5 ? 2 : 3;
        }

        public string ShortCaption(int lang)
        {
            return WindowLabel(lang) + " " + Percent(Remaining);
        }

        public string Caption(int lang, bool compact)
        {
            string caption = ShortCaption(lang);
            if (!Reset.HasValue) return caption;

            var local = UnixEpoch.AddSeconds(Reset.Value).ToLocalTime();
            string time = local.ToString(Minutes >= MinutesPerDay ? "MM/dd HH:mm" : "HH:mm", CultureInfo.InvariantCulture);
            string resetLabel = compact ? "" : Localize(lang, "Reset ", "重置 ", "重設 ");
            return caption + " · " + resetLabel + time;
        }

        public string Detail(int lang, long nowUnix)
        {
            string detail = WindowLabel(lang) + " · "
                + Localize(lang, "Used ", "已用 ", "已用 ") + Percent(used) + " · "
                + Localize(lang, "Remaining ", "剩余 ", "剩餘 ") + Percent(Remaining);
            if (!Reset.HasValue) return detail;

            var local = UnixEpoch.AddSeconds(Reset.Value).ToLocalTime();
            detail += Environment.NewLine + Localize(lang, "Reset ", "重置 ", "重設 ")
                + local.ToString("yyyy/MM/dd HH:mm", CultureInfo.InvariantCulture);

            long seconds = Math.Max(0, Reset.Value - Math.Max(nowUnix, MinUnixSeconds));
            return detail + " · " + RemainingTime(lang, seconds);
        }

        private string WindowLabel(int lang)
        {
            if (Minutes == 0) return Localize(lang, "Window", "用量窗口", "用量區間");
            if (Minutes == MinutesPerWeek) return Localize(lang, "Weekly", "每周", "每週");
            if (Minutes % MinutesPerDay == 0)
                return Minutes / MinutesPerDay + Localize(lang, "d", " 天", " 天");
            if (Minutes % 60 == 0) return Minutes / 60 + Localize(lang, "h", " 小时", " 小時");
            return Minutes + Localize(lang, "m", " 分钟", " 分鐘");
        }

        private static string RemainingTime(int lang, long seconds)
        {
            var duration = TimeSpan.FromSeconds(seconds);
            if (duration.Days > 0)
                return duration.Days + Localize(lang, "d ", " 天 ", " 天 ")
                    + duration.Hours + Localize(lang, "h", " 小时", " 小時");
            if (duration.Hours > 0)
                return duration.Hours + Localize(lang, "h ", " 小时 ", " 小時 ")
                    + duration.Minutes + Localize(lang, "m", " 分钟", " 分鐘");
            if (duration.Minutes > 0) return duration.Minutes + Localize(lang, "m", " 分钟", " 分鐘");
            return duration.Seconds + Localize(lang, "s", " 秒", " 秒");
        }

        private static string Percent(double number)
        {
            if (number > 0 && number < 0.01) return "<0.01%";
            if (number > 99.99 && number < 100) return ">99.99%";
            return number.ToString("0.##", CultureInfo.InvariantCulture) + "%";
        }

        private static string Localize(int lang, string english, string simplified, string traditional)
        {
            return lang == 1 ? simplified : lang == 2 ? traditional : english;
        }
    }

    public static QuotaModel Parse(string resultJson, long nowUnix)
    {
        if (string.IsNullOrWhiteSpace(resultJson)) return null;

        IDictionary<string, object> result;
        try
        {
            result = new JavaScriptSerializer().DeserializeObject(resultJson) as IDictionary<string, object>;
        }
        catch (ArgumentException)
        {
            return null;
        }
        catch (InvalidOperationException)
        {
            return null;
        }
        catch (OverflowException)
        {
            return null;
        }

        var mapValue = Field(result, "rateLimitsByLimitId");
        var limitsMap = mapValue as IDictionary<string, object>;
        if (mapValue != null && limitsMap == null) return null;

        object limitValue = limitsMap != null && limitsMap.Count > 0
            ? Field(limitsMap, "codex")
            : Field(result, "rateLimits");
        var limit = limitValue as IDictionary<string, object>;
        if (limit == null) return null;

        object limitId = Field(limit, "limitId");
        if (limitId != null && !string.Equals(limitId as string, "codex", StringComparison.Ordinal)) return null;

        var primary = ParseWindow(Field(limit, "primary"), nowUnix);
        var secondary = ParseWindow(Field(limit, "secondary"), nowUnix);
        if (primary == null) return secondary == null ? null : new QuotaModel(new[] { secondary });
        if (secondary == null) return new QuotaModel(new[] { primary });
        if (secondary.Minutes > 0 && (primary.Minutes == 0 || secondary.Minutes < primary.Minutes))
            return new QuotaModel(new[] { secondary, primary });
        return new QuotaModel(new[] { primary, secondary });
    }

    private static Bucket ParseWindow(object value, long nowUnix)
    {
        var window = value as IDictionary<string, object>;
        double usedPercent;
        if (!TryNumber(Field(window, "usedPercent"), out usedPercent) || usedPercent < 0 || usedPercent > 100)
            return null;

        object resetValue = Field(window, "resetsAt");
        long? reset = null;
        if (resetValue != null)
        {
            long seconds;
            if (!TryInteger(resetValue, MinUnixSeconds, MaxUnixSeconds, out seconds) || seconds <= nowUnix)
                return null;
            reset = seconds;
        }

        long minutes;
        TryInteger(Field(window, "windowDurationMins"), 1, int.MaxValue, out minutes);
        return new Bucket((int)minutes, usedPercent, reset);
    }

    private static object Field(IDictionary<string, object> obj, string name)
    {
        object value;
        return obj != null && obj.TryGetValue(name, out value) ? value : null;
    }

    private static bool TryInteger(object value, long minimum, long maximum, out long number)
    {
        number = 0;
        double numeric;
        if (!TryNumber(value, out numeric) || numeric < minimum || numeric > maximum || numeric != Math.Truncate(numeric))
            return false;
        if (value is decimal && (decimal)value != decimal.Truncate((decimal)value))
            return false;
        number = (long)numeric;
        return true;
    }

    private static bool TryNumber(object value, out double number)
    {
        number = 0;
        if (!(value is int || value is long || value is decimal || value is double)) return false;
        number = Convert.ToDouble(value, CultureInfo.InvariantCulture);
        return !double.IsNaN(number) && !double.IsInfinity(number);
    }
}
