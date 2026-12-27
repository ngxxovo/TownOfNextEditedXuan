using AmongUs.GameOptions;
using Hazel;
using System;
using System.Text;
using TONE.Modules;
using TONE.Roles.Core;
using TONE.Roles.Core.AssignManager;
using UnityEngine;
using static TONE.Translator;
using static TONE.Utils;

namespace TONE;

internal class KaiyuanMode : GameModeBase
{
    public override CustomGameMode GameMode => CustomGameMode.Kaiyuan;
    private const int Id = 67_233_001;

    public static OptionItem ExileGoodCount;
    public static OptionItem AttendantCount;
    public static OptionItem AttendantKillCooldown;

    public static int ExiledGoodCount;

    public override bool CanReport => true;
    public override bool CanCloseDoors => true;
    public override bool NormalTaskText => true;

    public override void SetupCustomOption()
    {
        TextOptionItem.Create(10000045, "MenuTitle.Kaiyuan", TabGroup.ModSettings)
            .SetGameMode(CustomGameMode.Kaiyuan)
            .SetColor(new Color32(212, 175, 55, byte.MaxValue));

        ExileGoodCount = IntegerOptionItem.Create(Id + 1, "Kaiyuan_ExileCount", new(1, 5, 1), 3, TabGroup.ModSettings, false)
            .SetGameMode(CustomGameMode.Kaiyuan)
            .SetColor(new Color32(212, 175, 55, byte.MaxValue))
            .SetHeader(true);

        AttendantCount = IntegerOptionItem.Create(Id + 2, "Kaiyuan_AttendantCount", new(1, 10, 1), 2, TabGroup.ModSettings, false)
            .SetGameMode(CustomGameMode.Kaiyuan)
            .SetColor(new Color32(212, 175, 55, byte.MaxValue))
            .SetValueFormat(OptionFormat.Players);

        AttendantKillCooldown = FloatOptionItem.Create(Id + 3, "Kaiyuan_AttendantKillCooldown", new(10f, 60f, 1f), 30f, TabGroup.ModSettings, false)
            .SetGameMode(CustomGameMode.Kaiyuan)
            .SetColor(new Color32(212, 175, 55, byte.MaxValue))
            .SetValueFormat(OptionFormat.Seconds);
    }

    public override void Init()
    {
        ExiledGoodCount = 0;
    }

    public override void SelectRoles()
    {
        ExiledGoodCount = 0;

        var random = IRandom.Instance;
        var players = Main.EnumeratePlayerControls().Shuffle(random).ToList();
        var gameMasters = new HashSet<byte>();

        foreach (var pc in players)
        {
            var isGameMaster = (Main.EnableGM.Value && pc.IsHost())
                || TagManager.AssignGameMaster(pc.FriendCode)
                || (RoleAssign.SetRoles.TryGetValue(pc.PlayerId, out var forcedRole) && forcedRole == CustomRoles.GM);

            if (!isGameMaster) continue;

            RoleAssign.RoleResult[pc.PlayerId] = CustomRoles.GM;
            gameMasters.Add(pc.PlayerId);
            Logger.Info($"Assign Game Master for [{pc.PlayerId}]{pc.GetRealName()}", "KaiyuanAssign");
        }

        var eligible = players.Where(pc => !gameMasters.Contains(pc.PlayerId)).ToList();
        if (eligible.Count == 0) return;

        var emperor = eligible[0];
        RoleAssign.RoleResult[emperor.PlayerId] = CustomRoles.Emperor;

        if (eligible.Count == 1)
        {
            Logger.Info("Assigned 1 Emperor only (not enough players for court roles)", "KaiyuanAssign");
            return;
        }

        if (eligible.Count == 2)
        {
            RoleAssign.RoleResult[eligible[1].PlayerId] = CustomRoles.Attendant;
            Logger.Warn("Kaiyuan needs at least 3 players; assigned Emperor + Attendant without an Impostor", "KaiyuanAssign");
            return;
        }

        // Attendants are crew-aligned knife carriers. The Impostor team is the
        // normal Impostor team selected by the game's NumImpostors option.
        var configuredImpostors = Mathf.Max(1, Main.RealOptionsData.GetInt(Int32OptionNames.NumImpostors));
        var maxImpostors = Mathf.Max(1, (eligible.Count - 1) / 2);
        var impostorCount = Mathf.Min(configuredImpostors, maxImpostors);

        var maxAttendants = Mathf.Max(0, eligible.Count - 1 - impostorCount);
        var configuredAttendants = AttendantCount.GetInt();
        var attendantCount = Mathf.Clamp(configuredAttendants, 1, Mathf.Max(1, maxAttendants));
        if (attendantCount > maxAttendants) attendantCount = maxAttendants;

        if (impostorCount != configuredImpostors)
        {
            Logger.Warn($"Kaiyuan impostor count {configuredImpostors} adjusted to {impostorCount} (eligible players: {eligible.Count})", "KaiyuanAssign");
        }

        if (attendantCount != configuredAttendants)
        {
            Logger.Warn($"Kaiyuan attendant count {configuredAttendants} adjusted to {attendantCount} (eligible players: {eligible.Count}, impostors: {impostorCount})", "KaiyuanAssign");
        }

        var index = 1;
        for (var i = 0; i < attendantCount && index < eligible.Count; i++, index++)
        {
            RoleAssign.RoleResult[eligible[index].PlayerId] = CustomRoles.Attendant;
        }

        for (var i = 0; i < impostorCount && index < eligible.Count; i++, index++)
        {
            RoleAssign.RoleResult[eligible[index].PlayerId] = CustomRoles.ImpostorTONE;
        }

        for (; index < eligible.Count; index++)
        {
            RoleAssign.RoleResult[eligible[index].PlayerId] = CustomRoles.CrewmateTONE;
        }

        var crewmateCount = eligible.Count - 1 - attendantCount - impostorCount;
        Logger.Info($"Assigned 1 Emperor, {attendantCount} Attendant(s), {impostorCount} Impostor(s) and {crewmateCount} Crewmate(s)", "KaiyuanAssign");
    }

    public override void SetPredicate() => GameEndCheckerForNormal.predicate = new KaiyuanGameEndPredicate();

    public override void AppendKcount(StringBuilder builder)
    {
        base.AppendKcount(builder);

        var emperor = Main.AllAlivePlayerControls.Count(x => x.Is(CustomRoles.Emperor));
        var attendants = Main.AllAlivePlayerControls.Count(x => x.Is(CustomRoles.Attendant));

        builder.Append("\n\r" + string.Format(GetString("Remaining.KaiyuanEmperor"), emperor));
        builder.Append("\n\r" + string.Format(GetString("Remaining.KaiyuanAttendant"), attendants));
    }

    public static void OnEmperorExile(PlayerControl target)
    {
        if (target == null) return;
        if (!target.GetCustomRole().IsCrewmate()) return;

        ExiledGoodCount++;
        Logger.Info($"Emperor exiled a good player [{target.PlayerId}]{target.GetRealName()}; count={ExiledGoodCount}/{ExileGoodCount.GetInt()}", "Kaiyuan");
    }

    public static bool HandlePrivateChannel(PlayerControl pc, string msg)
    {
        if (!AmongUsClient.Instance.AmHost) return false;
        if (pc == null || !pc.IsAlive()) return false;
        if (!pc.Is(CustomRoles.Emperor) && !pc.Is(CustomRoles.Attendant)) return false;

        var text = msg.Trim();
        if (text.StartsWith("/cmd", StringComparison.OrdinalIgnoreCase))
            text = "/" + text[4..].TrimStart();

        if (!text.StartsWith("/ky", StringComparison.OrdinalIgnoreCase)) return false;

        var body = text.Length > 3 ? text[3..].Trim() : string.Empty;
        if (string.IsNullOrEmpty(body))
        {
            SendMessage(GetString("Kaiyuan.ChannelUsage"), pc.PlayerId, noReplay: true);
            return true;
        }

        var titleColor = GetRoleColor(CustomRoles.Emperor);
        var title = ColorString(titleColor, $"{GetString("Kaiyuan.ChannelTitle")} ~ <size=1.25>{pc.GetRealName(clientData: true)}</size>");
        var message = ColorString(titleColor, body);

        foreach (var x in Main.EnumerateAlivePlayerControls().Where(x => x.Is(CustomRoles.Emperor) || x.Is(CustomRoles.Attendant)))
        {
            SendMessage(message, x.PlayerId, title, noReplay: true);
        }

        return true;
    }
}

public class EmperorRole : RoleBase
{
    public override CustomRoles Role => CustomRoles.Emperor;
    public override CustomRoles ThisRoleBase => CustomRoles.Crewmate;
    public override Custom_RoleType ThisRoleType => Custom_RoleType.None;

    private Vector2 FrozenPosition;
    private bool HasFrozenPosition;
    private bool WasInMeeting;
    private float NextFreezeTime;

    public override void Add(byte playerId)
    {
        HasFrozenPosition = false;
        WasInMeeting = false;

        var player = playerId.GetPlayer();
        if (player != null) NotifyRoles(SpecifyTarget: player);
    }

    public override bool HasTasks(NetworkedPlayerInfo player, CustomRoles role, bool ForRecompute) => false;

    public override bool OnCheckMurderAsTarget(PlayerControl killer, PlayerControl target) => false;

    public override bool KnowRoleTarget(PlayerControl seer, PlayerControl target) => target.Is(CustomRoles.Emperor);

    public override string PlayerKnowTargetColor(PlayerControl seer, PlayerControl target)
        => target.Is(CustomRoles.Emperor) ? GetRoleColorCode(CustomRoles.Emperor) : string.Empty;

    public override bool OthersKnowTargetRoleColor(PlayerControl seer, PlayerControl target)
        => target.Is(CustomRoles.Emperor);

    public override void OnFixedUpdate(PlayerControl player, bool lowLoad, long nowTime, int timerLowLoad)
    {
        if (!AmongUsClient.Instance.AmHost) return;
        if (!Main.IntroDestroyed) return;

        if (!player.IsAlive())
        {
            HasFrozenPosition = false;
            WasInMeeting = false;
            return;
        }

        if (GameStates.IsMeeting)
        {
            WasInMeeting = true;
            return;
        }

        if (!HasFrozenPosition || WasInMeeting)
        {
            FrozenPosition = player.transform.position;
            HasFrozenPosition = true;
            WasInMeeting = false;
            return;
        }

        if (Time.time < NextFreezeTime) return;

        if (Vector2.Distance(player.transform.position, FrozenPosition) > 0.1f)
        {
            player.RevertFreeze(FrozenPosition);
            NextFreezeTime = Time.time + 0.1f;
        }
    }

    public override bool RoleCommand(PlayerControl pc, string msg, bool isUI = false)
        => KaiyuanMode.HandlePrivateChannel(pc, msg);
}

public class AttendantRole : RoleBase
{
    public override CustomRoles Role => CustomRoles.Attendant;
    public override bool IsDesyncRole => true;
    public override CustomRoles ThisRoleBase => CustomRoles.Impostor;
    public override Custom_RoleType ThisRoleType => Custom_RoleType.None;

    public override void Add(byte playerId)
    {
        var player = playerId.GetPlayer();
        if (player != null) NotifyRoles();
    }

    public override void ApplyGameOptions(IGameOptions opt, byte playerId) => opt.SetVision(false);

    public override bool CanUseKillButton(PlayerControl pc) => pc.IsAlive();

    public override bool CanUseSabotage(PlayerControl pc) => false;

    public override bool CanUseImpostorVentButton(PlayerControl pc) => false;

    public override void SetKillCooldown(byte id)
        => Main.AllPlayerKillCooldown[id] = KaiyuanMode.AttendantKillCooldown.GetFloat();

    public override bool KnowRoleTarget(PlayerControl seer, PlayerControl target)
        => seer.Is(CustomRoles.Emperor) || seer.Is(CustomRoles.Attendant);

    public override string PlayerKnowTargetColor(PlayerControl seer, PlayerControl target)
        => KnowRoleTarget(seer, target) ? GetRoleColorCode(CustomRoles.Attendant) : string.Empty;

    public override bool OthersKnowTargetRoleColor(PlayerControl seer, PlayerControl target)
        => KnowRoleTarget(seer, target);

    public override void OnMurderPlayerAsTarget(PlayerControl killer, PlayerControl target, bool inMeeting, bool isSuicide)
    {
        if (!AmongUsClient.Instance.AmHost) return;
        if (GameModeBase.GetGameMode() != CustomGameMode.Kaiyuan) return;
        if (CustomWinnerHolder.WinnerTeam != CustomWinner.Default) return;

        var emperor = Main.EnumerateAlivePlayerControls().FirstOrDefault(pc => pc.Is(CustomRoles.Emperor));
        if (emperor == null || !emperor.IsAlive()) return;

        Logger.Info($"Attendant [{target.PlayerId}]{target.GetRealName()} died; Emperor [{emperor.PlayerId}]{emperor.GetRealName()} dies with them", "Kaiyuan");
        emperor.RpcMurderPlayer(emperor);
    }

    public override bool RoleCommand(PlayerControl pc, string msg, bool isUI = false)
        => KaiyuanMode.HandlePrivateChannel(pc, msg);
}

[HarmonyPatch(typeof(PlayerControl), nameof(PlayerControl.CanMove), MethodType.Getter)]
class EmperorCanMovePatch
{
    public static void Postfix(PlayerControl __instance, ref bool __result)
    {
        if (!__result) return;
        if (__instance == null || __instance != PlayerControl.LocalPlayer) return;
        if (GameModeBase.GetGameMode() != CustomGameMode.Kaiyuan) return;
        if (!Main.IntroDestroyed || GameStates.IsMeeting) return;
        if (!__instance.Is(CustomRoles.Emperor)) return;

        __result = false;
    }
}

public class KaiyuanGameEndPredicate : GameEndPredicate
{
    public override bool CheckForEndGame(out GameOverReason reason)
    {
        reason = GameOverReason.ImpostorsByVote;

        if (CustomWinnerHolder.WinnerTeam == CustomWinner.Default
            && KaiyuanMode.ExiledGoodCount >= KaiyuanMode.ExileGoodCount.GetInt())
        {
            CustomWinnerHolder.ResetAndSetWinner(CustomWinner.Impostor);
            CustomWinnerHolder.WinnerRoles.Add(CustomRoles.ImpostorTONE);
            Logger.Info($"Emperor exiled {KaiyuanMode.ExiledGoodCount} good players; Impostors win", "Kaiyuan");
            return true;
        }

        if (!new GameEndCheckerForNormal.NormalGameEndPredicate().CheckForEndGame(out reason))
            return false;

        if (CustomWinnerHolder.WinnerRoles.Count == 0 && CustomWinnerHolder.WinnerIds.Count == 0)
        {
            if (CustomWinnerHolder.WinnerTeam == CustomWinner.Impostor)
            {
                CustomWinnerHolder.WinnerRoles.Add(CustomRoles.ImpostorTONE);
            }
            else if (CustomWinnerHolder.WinnerTeam == CustomWinner.Crewmate)
            {
                CustomWinnerHolder.WinnerRoles.Add(CustomRoles.CrewmateTONE);
                CustomWinnerHolder.WinnerRoles.Add(CustomRoles.Emperor);
                CustomWinnerHolder.WinnerRoles.Add(CustomRoles.Attendant);
            }
        }

        return true;
    }
}
