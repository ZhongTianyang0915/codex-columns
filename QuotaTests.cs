using System;
using System.Globalization;

internal static class QuotaTests
{
    private const long Now = 1798155000;
    private static int passed;

    private static int Main()
    {
        try
        {
            Run("prefers the Codex entry and sorts by actual duration", PrefersCodexAndSorts);
            Run("falls back only if the map is missing or empty", FallsBackOnlyWithoutEntries);
            Run("rejects different limits", RejectsDifferentLimits);
            Run("skips absent and invalid percentages", RequiresValidUsedPercent);
            Run("returns null for malformed payloads", RejectsMalformedInput);
            Run("keeps zero percent remaining and applies exact color boundaries", AppliesColorBoundaries);
            Run("drops expired windows and keeps permanent valid windows", DropsExpiredWindows);
            Run("shows one weekly window without requiring a short window", ShowsSingleWeeklyWindow);
            Run("formats local resets, details and all languages", FormatsWindows);
            Run("a short window can expire before a weekly one", StaggeredReset);
            Console.WriteLine("Passed " + passed + " quota model tests.");
            return 0;
        }
        catch (Exception error)
        {
            Console.Error.WriteLine(error.Message);
            return 1;
        }
    }

    private static void Run(string name, Action test)
    {
        try
        {
            test();
            passed++;
        }
        catch (Exception error)
        {
            throw new InvalidOperationException(name + ": " + error.Message, error);
        }
    }

    private static void PrefersCodexAndSorts()
    {
        var model = QuotaModel.Parse(
            @"{""rateLimitsByLimitId"":{""other"":{""primary"":{""usedPercent"":90}},""codex"":{""primary"":{""usedPercent"":35,""windowDurationMins"":10080},""secondary"":{""usedPercent"":18,""windowDurationMins"":300},""credits"":{""balance"":""123""}}},""rateLimits"":{""primary"":{""usedPercent"":85}}}", Now);
        Check(model != null && model.Windows.Length == 2, "expected both Codex windows");
        Check(model.Windows[0].Minutes == 300 && model.Windows[0].Remaining == 82, "expected shorter window first");
        Check(model.Windows[1].Minutes == 10080 && model.Windows[1].Remaining == 65, "expected weekly window second");
    }

    private static void FallsBackOnlyWithoutEntries()
    {
        Check(ParseBucket(@"{""primary"":{""usedPercent"":20}}") != null, "missing map should have fallback");
        Check(QuotaModel.Parse(@"{""rateLimitsByLimitId"":{},""rateLimits"":{""limitId"":""codex"",""primary"":{""usedPercent"":20}}}", Now) != null, "empty map should have fallback");
        Check(QuotaModel.Parse(@"{""rateLimitsByLimitId"":{""other"":{}},""rateLimits"":{""limitId"":""codex"",""primary"":{""usedPercent"":20}}}", Now) == null, "nonempty map must not use fallback");
        Check(QuotaModel.Parse(@"{""rateLimitsByLimitId"":null,""rateLimits"":{""primary"":{""usedPercent"":20}}}", Now) != null, "null map should have fallback");
        Check(QuotaModel.Parse(@"{""rateLimitsByLimitId"":[],""rateLimits"":{""primary"":{""usedPercent"":20}}}", Now) == null, "invalid map must not use fallback");
        Check(QuotaModel.Parse(@"{""rateLimitsByLimitId"":{""codex"":null},""rateLimits"":{""primary"":{""usedPercent"":20}}}", Now) == null, "null Codex map entry must not use fallback");
    }

    private static void RejectsDifferentLimits()
    {
        Check(ParseBucket(@"{""limitId"":""other"",""primary"":{""usedPercent"":20}}") == null, "legacy different limit must be ignored");
        Check(QuotaModel.Parse(@"{""rateLimitsByLimitId"":{""other"":{""limitId"":""codex"",""primary"":{""usedPercent"":20}}}}", Now) == null, "a different map entry must be ignored");
        Check(QuotaModel.Parse(@"{""rateLimitsByLimitId"":{""codex"":{""limitId"":""other"",""primary"":{""usedPercent"":20}}}}", Now) == null, "mismatched limit identity must be ignored");
    }

    private static void RequiresValidUsedPercent()
    {
        Check(ParseBucket(@"{""primary"":null,""secondary"":{}}") == null, "missing percent must not create a window");
        foreach (string invalid in new[] { "null", "true", @"""10""", "[]", "-1", "100.1" })
        {
            var model = ParseBucket(@"{""primary"":{""usedPercent"":" + invalid + @"},""secondary"":{""usedPercent"":10}}");
            Check(model != null && model.Windows.Length == 1 && model.Windows[0].Remaining == 90, "invalid percent must be skipped: " + invalid);
        }
    }

    private static void RejectsMalformedInput()
    {
        foreach (string invalid in new[] { null, "", " ", "{", "[]", "null", "42", @"{""error"":{}}", @"{""rateLimits"":false}" })
            Check(QuotaModel.Parse(invalid, Now) == null, "malformed input must not escape or create a model");
        string deeplyNested = new string('[', 110) + "0" + new string(']', 110);
        Check(QuotaModel.Parse(deeplyNested, Now) == null, "parser recursion limit must not escape");
    }

    private static void AppliesColorBoundaries()
    {
        CheckLevel("0", 100, 0);
        CheckLevel("50", 50, 0);
        CheckLevel("50.5", 49.5, 1);
        CheckLevel("80", 20, 1);
        CheckLevel("80.5", 19.5, 2);
        CheckLevel("95", 5, 2);
        CheckLevel("95.5", 4.5, 3);
        CheckLevel("100", 0, 3);
        var zero = ParseBucket(@"{""primary"":{""usedPercent"":100}}").Windows[0];
        Check(zero.Caption(0, false) == "Window 0%", "an exhausted window should display 0%");
    }

    private static void DropsExpiredWindows()
    {
        string expired = (Now - 1).ToString(CultureInfo.InvariantCulture);
        string now = Now.ToString(CultureInfo.InvariantCulture);
        string future = (Now + 60).ToString(CultureInfo.InvariantCulture);
        var model = ParseBucket(@"{""primary"":{""usedPercent"":90,""resetsAt"":" + expired
            + @"},""secondary"":{""usedPercent"":0,""resetsAt"":" + future + "}}");
        Check(model != null && model.Windows.Length == 1 && model.Windows[0].Reset == Now + 60, "future sibling must survive");
        Check(ParseBucket(@"{""primary"":{""usedPercent"":80,""resetsAt"":" + now + "}}") == null, "reset exactly now is expired");
        Check(ParseBucket(@"{""primary"":{""usedPercent"":80,""resetsAt"":9223372036854775807}}") == null, "unrepresentable reset must be skipped");
        model = ParseBucket(@"{""primary"":{""usedPercent"":80},""secondary"":{""usedPercent"":12,""resetsAt"":null,""windowDurationMins"":75}}");
        Check(model != null && model.Windows.Length == 2, "missing and null resets are valid");
        Check(model.Windows[0].Minutes == 75 && model.Windows[1].Minutes == 0 && model.Windows[1].Reset == null, "unknown duration sorts after a known duration");
    }

    private static void ShowsSingleWeeklyWindow()
    {
        var model = ParseBucket(@"{""primary"":null,""secondary"":{""usedPercent"":35,""windowDurationMins"":10080}}");
        Check(model != null && model.Windows.Length == 1, "expected the weekly window with primary absent");
        Check(model.Windows[0].Caption(0, false) == "Weekly 65%", "a single weekly window keeps its duration label");
    }

    private static void StaggeredReset()
    {
        var data = ParseBucket(@"{""primary"":{""usedPercent"":99,""windowDurationMins"":300,""resetsAt"":1798155030},""secondary"":{""usedPercent"":73,""windowDurationMins"":10080,""resetsAt"":1798160000}}");
        Check(data.Windows.Length == 2, "both windows should start visible");
        var stillValid = data.ValidAt(Now + 30);
        Check(stillValid.Windows.Length == 1 && stillValid.Windows[0].ShortCaption(0) == "Weekly 27%", "keep weekly quota");
        Check(data.ValidAt(Now + 5000) == null, "clear expired readings");
    }

    private static void FormatsWindows()
    {
        string reset = (Now + 3900).ToString(CultureInfo.InvariantCulture);
        var model = ParseBucket(@"{""primary"":{""usedPercent"":18,""windowDurationMins"":300,""resetsAt"":" + reset + "}}");
        var window = model.Windows[0];
        var local = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(Now + 3900).ToLocalTime();
        Check(window.Caption(0, false) == "5h 82% · Reset " + local.ToString("HH:mm", CultureInfo.InvariantCulture), "caption should show the local reset time");
        Check(window.Caption(0, true).Contains("82%"), "compact caption should keep the percentage");
        Check(window.Caption(1, false).Contains("重置") && window.Caption(2, false).Contains("重設"), "caption should localize the reset label");
        string detail = window.Detail(0, Now);
        Check(detail.Contains("18%") && detail.Contains("82%"), "detail should show used and remaining percentages");
        Check(detail.Contains(local.ToString("yyyy/MM/dd HH:mm", CultureInfo.InvariantCulture)), "detail should show the full local reset date and time");
        Check(detail.Contains("1h 5m"), "detail should show a remaining countdown");
        var weekly = ParseBucket(@"{""secondary"":{""usedPercent"":35,""windowDurationMins"":10080,""resetsAt"":" + reset + "}}").Windows[0];
        Check(weekly.Caption(0, false) == "Weekly 65% · Reset " + local.ToString("MM/dd HH:mm", CultureInfo.InvariantCulture), "weekly caption should include the local date");
        Check(window.Detail(0, Now + 3900).Contains("0s"), "an elapsed countdown should display zero");
        Check(window.Detail(1, Now).Contains("已用") && window.Detail(2, Now).Contains("剩餘"), "detail should localize labels");
    }

    private static void CheckLevel(string used, double remaining, int level)
    {
        var model = ParseBucket(@"{""primary"":{""usedPercent"":" + used + "}}");
        Check(model != null && model.Windows.Length == 1
            && model.Windows[0].Remaining == remaining && model.Windows[0].Level == level,
            "unexpected remaining percent or level for " + used + "% used");
    }

    private static QuotaModel ParseBucket(string bucket)
    {
        return QuotaModel.Parse(@"{""rateLimits"":" + bucket + "}", Now);
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
