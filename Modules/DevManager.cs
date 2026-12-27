using System;
using System.Collections;
using System.IO;
using System.Text.RegularExpressions;
using UnityEngine.Networking;

namespace TONE;

public class DevUser(string code = "", string color = "null", string userType = "null", string tag = "null", bool isUp = false, bool isDev = false, bool deBug = false, bool colorCmd = false, bool nameCmd = false, string upName = "未认证用户")
{
    public string Code { get; set; } = code;
    public string Color { get; set; } = color;
    public string UserType { get; set; } = userType;
    public string Tag { get; set; } = tag;
    public bool IsUp { get; set; } = isUp;
    public bool IsDev { get; set; } = isDev;
    public bool DeBug { get; set; } = deBug;
    public bool ColorCmd { get; set; } = colorCmd;
    public bool NameCmd { get; set; } = nameCmd;
    public string UpName { get; set; } = upName;

    public bool HasTag() => Tag != "null";
    public string GetTag()
    {
        string tagColorFilePath = @$"{Main.Path}/TONEX-DATA/Tags/SPONSOR_TAGS/{Code}.txt";

        if (Color == "null" || Color == string.Empty) return $"{Tag}";
        var startColor = Color.TrimStart('#');

        if (File.Exists(tagColorFilePath))
        {
            var ColorCode = File.ReadAllText(tagColorFilePath);
            if (Utils.CheckColorHex(ColorCode)) startColor = ColorCode;
        }
        string t1 = Tag switch
        {
            "#Dev" => Translator.GetString("Developer"),
            "#Contributor" => Translator.GetString("Contributor"),
            _ => Tag
        };
        return $"<color=#{startColor}>{t1}</color>";
    }
}

public static class DevManager
{
    private readonly static DevUser DefaultDevUser = new();
    public readonly static List<DevUser> DevUserList = [];

    private readonly static string RemoteCachePath = @$"{Main.Path}/TONEX-DATA/DevUsers.remote.txt";
    private readonly static string ContributorCachePath = @$"{Main.Path}/TONEX-DATA/Contributors.remote.txt";
    private const string RemoteDevUsersUrl = "https://raw.githubusercontent.com/ngxxovo/TownOfNextEditedXuan/main/TONEX-Record/DevUsers.txt";
    private const string RemoteContributorsUrl = "https://raw.githubusercontent.com/ngxxovo/TownOfNextEditedXuan/main/TONEX-Record/Contributors.txt";
    private const int RemoteTimeoutSeconds = 10;

    private readonly static Dictionary<string, DevUser> RemoteDevUsers = [];
    private readonly static Dictionary<string, DevUser> RemoteContributors = [];
    private readonly static HashSet<string> TrustedDevCodes = [];
    private static bool remoteFetchInProgress;
    private static bool contributorFetchInProgress;

    private static readonly Regex FriendCodePattern = new(@"^[^#\s]+#[0-9]{4}$", RegexOptions.Compiled);

    private static readonly Dictionary<string, DevUser> BuiltInDevUsers = new()
    {
        ["funnyfuse#5013"] = new DevUser(
            code: "funnyfuse#5013",
            color: "#7fd3ff",
            userType: "s_cr",
            tag: "#Dev",
            isUp: true,
            isDev: true,
            deBug: true,
            colorCmd: true,
            nameCmd: true,
            upName: "TONEX Developer"),
        ["stridevery#0863"] = new DevUser(
            code: "stridevery#0863",
            color: "#7fd3ff",
            userType: "s_cr",
            tag: "#Dev",
            isUp: true,
            isDev: true,
            deBug: true,
            colorCmd: true,
            nameCmd: true,
            upName: "TONEX Developer"),
        ["comicaloak#0886"] = new DevUser(
            code: "comicaloak#0886",
            color: "#7fd3ff",
            userType: "s_cr",
            tag: "#Dev",
            isUp: true,
            isDev: true,
            deBug: true,
            colorCmd: true,
            nameCmd: true,
            upName: "TONEX Developer")
    };

    public static bool IsTrustedDev(string code) => !string.IsNullOrEmpty(code) && TrustedDevCodes.Contains(code);

    public static void Init()
    {
        try
        {
            Directory.CreateDirectory(@$"{Main.Path}/TONEX-DATA");

            if (File.Exists(RemoteCachePath))
            {
                var cached = new Dictionary<string, DevUser>();
                if (TryParseDevUsers(File.ReadAllText(RemoteCachePath), cached, strict: true))
                {
                    RemoteDevUsers.Clear();
                    foreach (var kvp in cached) RemoteDevUsers[kvp.Key] = kvp.Value;
                }
                else
                {
                    Logger.Warn("Ignoring invalid remote developer cache.", "DevManager");
                }
            }

            if (File.Exists(ContributorCachePath))
            {
                var cached = new Dictionary<string, DevUser>();
                if (TryParseContributors(File.ReadAllText(ContributorCachePath), cached, strict: true))
                {
                    RemoteContributors.Clear();
                    foreach (var kvp in cached) RemoteContributors[kvp.Key] = kvp.Value;
                }
                else
                {
                    Logger.Warn("Ignoring invalid remote contributor cache.", "DevManager");
                }
            }

            ApplyDevUsers();
            Logger.Info($"Loaded {BuiltInDevUsers.Count} built-in developer(s), {RemoteDevUsers.Count} cached remote developer(s), {RemoteContributors.Count} cached contributor(s).", "DevManager");
        }
        catch (Exception ex)
        {
            Logger.Error($"Failed to load developer/contributor lists: {ex}", "DevManager");
        }
    }

    public static IEnumerator FetchRemoteList()
    {
        if (remoteFetchInProgress) yield break;
        remoteFetchInProgress = true;

        Logger.Info("Fetching remote developer list...", "DevManager");
        var request = UnityWebRequest.Get(RemoteDevUsersUrl);
        request.timeout = RemoteTimeoutSeconds;
        yield return request.SendWebRequest();

        if (request.result != UnityWebRequest.Result.Success)
        {
            Logger.Warn($"Failed to fetch remote developer list: {request.error}", "DevManager");
            request.Dispose();
            remoteFetchInProgress = false;
            yield break;
        }

        var content = request.downloadHandler?.text ?? "";
        request.Dispose();

        var parsed = new Dictionary<string, DevUser>();
        if (!TryParseDevUsers(content, parsed, strict: true))
        {
            Logger.Warn("Remote developer list is invalid; keeping previous entries.", "DevManager");
            remoteFetchInProgress = false;
            yield break;
        }

        RemoteDevUsers.Clear();
        foreach (var kvp in parsed) RemoteDevUsers[kvp.Key] = kvp.Value;

        try
        {
            File.WriteAllText(RemoteCachePath, content);
        }
        catch (Exception ex)
        {
            Logger.Warn($"Failed to write remote developer cache: {ex.Message}", "DevManager");
        }

        ApplyDevUsers();
        Logger.Info($"Loaded {RemoteDevUsers.Count} remote developer(s).", "DevManager");
        remoteFetchInProgress = false;
    }

    public static IEnumerator FetchContributorList()
    {
        if (contributorFetchInProgress) yield break;
        contributorFetchInProgress = true;

        Logger.Info("Fetching remote contributor list...", "DevManager");
        var request = UnityWebRequest.Get(RemoteContributorsUrl);
        request.timeout = RemoteTimeoutSeconds;
        yield return request.SendWebRequest();

        if (request.result != UnityWebRequest.Result.Success)
        {
            Logger.Warn($"Failed to fetch remote contributor list: {request.error}", "DevManager");
            request.Dispose();
            contributorFetchInProgress = false;
            yield break;
        }

        var content = request.downloadHandler?.text ?? "";
        request.Dispose();

        var parsed = new Dictionary<string, DevUser>();
        if (!TryParseContributors(content, parsed, strict: true))
        {
            Logger.Warn("Remote contributor list is invalid; keeping previous entries.", "DevManager");
            contributorFetchInProgress = false;
            yield break;
        }

        RemoteContributors.Clear();
        foreach (var kvp in parsed) RemoteContributors[kvp.Key] = kvp.Value;

        try
        {
            File.WriteAllText(ContributorCachePath, content);
        }
        catch (Exception ex)
        {
            Logger.Warn($"Failed to write remote contributor cache: {ex.Message}", "DevManager");
        }

        ApplyDevUsers();
        Logger.Info($"Loaded {RemoteContributors.Count} remote contributor(s).", "DevManager");
        contributorFetchInProgress = false;
    }

    private static void ApplyDevUsers()
    {
        TrustedDevCodes.Clear();
        var merged = new Dictionary<string, DevUser>();

        // Built-in developers are always trusted, even without a remote list entry.
        foreach (var kvp in BuiltInDevUsers)
        {
            merged[kvp.Key] = kvp.Value;
            TrustedDevCodes.Add(kvp.Key);
        }

        foreach (var kvp in RemoteDevUsers)
        {
            TrustedDevCodes.Add(kvp.Key);
            merged[kvp.Key] = kvp.Value;
        }

        // Contributors only receive the Contributor display/chat identity, not developer commands.
        // Developer entries take priority if the same friend code appears in both lists.
        foreach (var kvp in RemoteContributors)
        {
            if (!merged.ContainsKey(kvp.Key))
                merged[kvp.Key] = kvp.Value;
        }

        DevUserList.Clear();
        DevUserList.AddRange(merged.Values);
    }

    private static bool TryParseDevUsers(string content, Dictionary<string, DevUser> target, bool strict)
    {
        target.Clear();
        if (string.IsNullOrEmpty(content)) return true;
        if (content[0] == '\uFEFF') content = content[1..];

        foreach (var rawLine in content.Split('\n'))
        {
            var line = rawLine.Trim();
            if (line.Length == 0 || line.StartsWith('#')) continue;

            var parts = line.Split('|', StringSplitOptions.TrimEntries);
            var code = parts[0];
            if (!FriendCodePattern.IsMatch(code))
            {
                Logger.Warn($"Invalid friend code in developer list: {code}", "DevManager");
                if (strict) return false;
                continue;
            }

            bool Flag(int index)
            {
                if (parts.Length <= index) return true;
                var value = parts[index].Trim();
                return !(value == "0" || value.Equals("false", StringComparison.OrdinalIgnoreCase));
            }

            target[code] = new DevUser(
                code: code,
                color: "#7fd3ff",
                userType: "s_cr",
                tag: "#Dev",
                isUp: Flag(2),
                isDev: true,
                deBug: Flag(1),
                colorCmd: Flag(3),
                nameCmd: Flag(4),
                upName: "TONEX Developer");
        }

        return true;
    }

    private static DevUser CreateContributor(string code, string title = "#Contributor", string color = "#ff0000") => new(
        code: code,
        color: color,
        userType: "s_cr",
        tag: title,
        isUp: false,
        isDev: false,
        deBug: false,
        colorCmd: false,
        nameCmd: false,
        upName: "TONEX Contributor");

    private static bool TryParseContributors(string content, Dictionary<string, DevUser> target, bool strict)
    {
        target.Clear();
        if (string.IsNullOrEmpty(content)) return true;
        if (content[0] == '\uFEFF') content = content[1..];

        foreach (var rawLine in content.Split('\n'))
        {
            var line = rawLine.Trim();
            if (line.Length == 0 || line.StartsWith('#')) continue;

            var parts = line.Split('|', StringSplitOptions.TrimEntries);
            var code = parts[0];
            if (!FriendCodePattern.IsMatch(code))
            {
                Logger.Warn($"Invalid friend code in contributor list: {code}", "DevManager");
                if (strict) return false;
                continue;
            }

            var title = parts.Length > 1 ? parts[1].Trim() : "";
            var color = parts.Length > 2 ? parts[2].Trim().TrimStart('#') : "";
            if (string.IsNullOrWhiteSpace(title)) title = "#Contributor";
            if (!Utils.CheckColorHex(color)) color = "ff0000";

            target[code] = CreateContributor(code, title, "#" + color);
        }

        return true;
    }

    public static bool IsDevUser(this string code) => DevUserList.Any(x => x.Code == code);
    public static DevUser GetDevUser(this string code) => code.IsDevUser() ? DevUserList.Find(x => x.Code == code) : DefaultDevUser;
    public static string GetUserType(this DevUser user)
    {
        string rolename = "Crewmate";

        if (user.UserType != "null" && user.UserType != string.Empty)
        {
            switch (user.UserType)
            {
                case "s_cr":
                    rolename = "<color=#ff0000>Contributor</color>";
                    break;
                case "s_bo":
                    rolename = "<color=#7f00ff>Booster</color>";
                    break;
                case "s_tr":
                    rolename = "<color=#f46e6e>Tester</color>";
                    break;
                case "s_jc":
                    rolename = "<color=#f46e6e>Junior Contributor</color>";
                    break;

                default:
                    if (user.UserType.StartsWith("s_"))
                    {
                        rolename = "<color=#ffff00>Sponsor</color>";
                    }
                    else if (user.UserType.StartsWith("t_"))
                    {
                        rolename = "<color=#00ffff>Translator</color>";
                    }
                    break;
            }
        }

        return rolename;
    }

}
