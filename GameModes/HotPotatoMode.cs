using AmongUs.GameOptions;
using Hazel;
using System.Text;
using TONE.Modules;
using TONE.Modules.Rpc;
using TONE.Roles.Core;
using TONE.Roles.Core.AssignManager;
using UnityEngine;
using static TONE.Translator;
using static TONE.Utils;

namespace TONE;

internal class HotPotatoMode : GameModeBase
{
    public override CustomGameMode GameMode => CustomGameMode.HotPotato;
    private const int Id = 67_232_001;

    public override bool ShowTimerBar => true;
    public override int TotalTime => GameTime.GetInt();

    public static OptionItem GameTime;
    public static OptionItem HotPotatoCount;
    public static OptionItem DeathCountdown;
    public static OptionItem ColdPotatoVentMaxTime;
    public static OptionItem ColdPotatoVentCooldown;
    public static OptionItem ColdPotatoVentCount;

    public override void SetupCustomOption()
    {
        TextOptionItem.Create(10000044, "MenuTitle.HotPotato", TabGroup.ModSettings)
            .SetGameMode(CustomGameMode.HotPotato)
            .SetColor(new Color32(255, 107, 53, byte.MaxValue));

        GameTime = IntegerOptionItem.Create(Id + 1, "HotPotato_GameTime", new(60, 900, 15), 300, TabGroup.ModSettings, false)
            .SetGameMode(CustomGameMode.HotPotato)
            .SetColor(new Color32(255, 107, 53, byte.MaxValue))
            .SetValueFormat(OptionFormat.Seconds)
            .SetHeader(true);

        HotPotatoCount = IntegerOptionItem.Create(Id + 2, "HotPotato_Count", new(1, 15, 1), 1, TabGroup.ModSettings, false)
            .SetGameMode(CustomGameMode.HotPotato)
            .SetColor(new Color32(255, 107, 53, byte.MaxValue))
            .SetValueFormat(OptionFormat.Players);

        DeathCountdown = FloatOptionItem.Create(Id + 3, "HotPotato_DeathCountdown", new(5f, 120f, 1f), 30f, TabGroup.ModSettings, false)
            .SetGameMode(CustomGameMode.HotPotato)
            .SetColor(new Color32(255, 107, 53, byte.MaxValue))
            .SetValueFormat(OptionFormat.Seconds);

        ColdPotatoVentMaxTime = FloatOptionItem.Create(Id + 4, "HotPotato_ColdVentMaxTime", new(1f, 60f, 1f), 10f, TabGroup.ModSettings, false)
            .SetGameMode(CustomGameMode.HotPotato)
            .SetColor(new Color32(127, 211, 255, byte.MaxValue))
            .SetValueFormat(OptionFormat.Seconds);

        ColdPotatoVentCooldown = FloatOptionItem.Create(Id + 5, "HotPotato_ColdVentCooldown", new(0f, 60f, 1f), 0f, TabGroup.ModSettings, false)
            .SetGameMode(CustomGameMode.HotPotato)
            .SetColor(new Color32(127, 211, 255, byte.MaxValue))
            .SetValueFormat(OptionFormat.Seconds);

        ColdPotatoVentCount = IntegerOptionItem.Create(Id + 6, "HotPotato_ColdVentCount", new(0, 15, 1), 3, TabGroup.ModSettings, false)
            .SetGameMode(CustomGameMode.HotPotato)
            .SetColor(new Color32(127, 211, 255, byte.MaxValue))
            .SetValueFormat(OptionFormat.Times);
    }

    public override void SelectRoles()
    {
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
            Logger.Info($"Assign Game Master for [{pc.PlayerId}]{pc.GetRealName()}", "HotPotatoAssign");
        }

        var eligible = players.Where(pc => !gameMasters.Contains(pc.PlayerId)).ToList();
        if (eligible.Count == 0) return;

        var configuredCount = HotPotatoCount.GetInt();
        var maxCount = Mathf.Max(1, eligible.Count - 1);
        var hotCount = Mathf.Clamp(configuredCount, 1, maxCount);
        if (hotCount != configuredCount)
        {
            Logger.Warn($"HotPotato count {configuredCount} adjusted to {hotCount} (eligible players: {eligible.Count})", "HotPotatoAssign");
        }

        for (var i = 0; i < eligible.Count; i++)
        {
            var pc = eligible[i];
            RoleAssign.RoleResult[pc.PlayerId] = i < hotCount ? CustomRoles.HotPotatoRole : CustomRoles.ColdPotato;
        }

        Logger.Info($"Assigned {hotCount} Hot Potato and {eligible.Count - hotCount} Cold Potato", "HotPotatoAssign");
    }

    public override void SetPredicate() => GameEndCheckerForNormal.predicate = new HotPotatoGameEndPredicate();

    public override void ReceiveRPC(MessageReader reader)
    {
        var targetId = reader.ReadByte();
        var text = reader.ReadString();
        CreateNewPopup(targetId, text);
    }

    public override void AppendKcount(StringBuilder builder)
    {
        var hot = Main.AllAlivePlayerControls.Count(x => x.Is(CustomRoles.HotPotatoRole));
        var cold = Main.AllAlivePlayerControls.Count(x => x.Is(CustomRoles.ColdPotato));

        builder.Append(string.Format(GetString("Remaining.HotPotato"), hot));
        builder.Append("\n\r" + string.Format(GetString("Remaining.ColdPotato"), cold));
    }

    public static void TransferHotPotato(PlayerControl from, PlayerControl to)
    {
        if (!AmongUsClient.Instance.AmHost || from == null || to == null) return;
        if (!from.IsAlive() || !to.IsAlive()) return;
        if (!from.Is(CustomRoles.HotPotatoRole) || !to.Is(CustomRoles.ColdPotato)) return;

        // Passing does not reset the timer. The recipient inherits the current
        // remaining time, but never less than 10 seconds.
        var remaining = from.GetRoleClass() is HotPotatoRole hotRole
            ? hotRole.RemainingTime
            : HotPotatoMode.DeathCountdown.GetFloat();
        var inheritedTimer = Mathf.Max(remaining, 10f);

        SetCustomRole(from, CustomRoles.ColdPotato);
        SetCustomRole(to, CustomRoles.HotPotatoRole);
        if (to.GetRoleClass() is HotPotatoRole newHotRole)
        {
            newHotRole.SetTimer(inheritedTimer);
        }

        to.ResetKillCooldown();
        to.SetKillCooldown(forceAnime: true);
        from.MarkDirtySettings();
        to.MarkDirtySettings();

        // The pass is presented with the vanilla Hide and Seek death popup
        // and the "became the new Hot Potato" text.
        AnnouncePass(to);

        NotifyRoles(SpecifyTarget: to);
        NotifyRoles(SpecifyTarget: from);
    }

    public static void OnHotPotatoExpired(PlayerControl player)
    {
        if (!AmongUsClient.Instance.AmHost || player == null || !player.IsAlive()) return;
        if (!player.Is(CustomRoles.HotPotatoRole)) return;
        if (GameModeBase.GetGameMode() != CustomGameMode.HotPotato) return;

        player.RpcMurderPlayer(player);
        if (player.IsAlive())
        {
            Logger.Warn($"Hot Potato timer kill failed for [{player.PlayerId}]{player.GetRealName()}", "HotPotato");
            return;
        }

        Logger.Info($"Hot Potato timer killed [{player.PlayerId}]{player.GetRealName()}", "HotPotato");

        var alivePlayers = Main.EnumerateAlivePlayerControls()
            .Where(x => x.PlayerId != player.PlayerId)
            .ToList();
        if (alivePlayers.Count <= 1) return;

        var coldPlayers = alivePlayers.Where(x => x.Is(CustomRoles.ColdPotato)).ToList();
        if (coldPlayers.Count == 0) return;

        var random = IRandom.Instance;
        var newHot = coldPlayers[random.Next(0, coldPlayers.Count)];
        if (newHot.inVent)
        {
            newHot.MyPhysics?.RpcBootFromVent(newHot.GetPlayerVentId());
        }

        SetCustomRole(newHot, CustomRoles.HotPotatoRole);
        Logger.Info($"New Hot Potato assigned to [{newHot.PlayerId}]{newHot.GetRealName()}", "HotPotato");
        newHot.ResetKillCooldown();
        newHot.SetKillCooldown(forceAnime: true);
        newHot.MarkDirtySettings();
        NotifyRoles();
    }

    private static void SetCustomRole(PlayerControl player, CustomRoles role)
    {
        player.GetRoleClass()?.OnRemove(player.PlayerId);
        player.RpcSetCustomRole(role);
        player.RpcChangeRoleBasis(role);
        player.GetRoleClass()?.OnAdd(player.PlayerId);
        player.MarkDirtySettings();

        // Vanilla clients receive role names from the host's name cache. Force
        // the affected player's name out once and retry briefly so a missed
        // role update cannot leave a stale Hot/Cold label on their screen.
        ForceNotifyTarget(player);
        _ = new LateTask(() => ForceNotifyTarget(player), 0.5f, "HotPotato Refresh Role Name");
    }

    private static void ForceNotifyTarget(PlayerControl target)
    {
        if (!AmongUsClient.Instance.AmHost || target == null) return;

        foreach (var key in Main.LastNotifyNames.Keys.Where(x => x.Item1 == target.PlayerId).ToArray())
        {
            Main.LastNotifyNames.Remove(key);
        }

        NotifyRoles(SpecifyTarget: target, NoCache: true, ForceLoop: true);
    }

    public static void AnnouncePass(PlayerControl newHolder)
    {
        if (!AmongUsClient.Instance.AmHost || newHolder == null) return;

        var announceText = GetString("HotPotato.BecameNewHolder");
        var message = $"{newHolder.PlayerId.ColoredPlayerName()} {announceText}";

        // Vanilla clients cannot receive the custom popup, so they get the same
        // announcement as a name notification.
        foreach (var pc in Main.EnumeratePlayerControls().Where(x => !x.IsModded()))
        {
            pc.Notify(message);
        }

        // Host and modded clients see the vanilla Hide and Seek death popup.
        CreateNewPopup(newHolder, announceText);

        var writer = MessageWriter.Get(SendOption.Reliable);
        writer.Write(newHolder.PlayerId);
        writer.Write(announceText);
        var sender = new RpcSyncGameModeStates(PlayerControl.LocalPlayer.NetId, writer);
        RpcUtils.LateBroadcastReliableMessage(sender);
    }
}

class HotPotatoGameEndPredicate : GameEndPredicate
{
    public override bool CheckForEndGame(out GameOverReason reason)
    {
        reason = GameOverReason.ImpostorsByKill;

        var alivePlayers = Main.EnumerateAlivePlayerControls().ToList();

        if (alivePlayers.Count <= 1)
        {
            CustomWinnerHolder.WinnerIds.Clear();
            if (alivePlayers.Count == 1)
            {
                CustomWinnerHolder.WinnerIds.Add(alivePlayers[0].PlayerId);
            }
            else
            {
                CustomWinnerHolder.ResetAndSetWinner(CustomWinner.None);
            }

            Main.DoBlockNameChange = true;
            return true;
        }

        if (GameModeBase.GetGameMode().GetGameModeClass().TimeEnded)
        {
            reason = GameOverReason.CrewmatesByTask;
            CustomWinnerHolder.WinnerIds.Clear();
            foreach (var pc in alivePlayers)
            {
                CustomWinnerHolder.WinnerIds.Add(pc.PlayerId);
            }

            Main.DoBlockNameChange = true;
            return true;
        }

        return false;
    }
}

public class HotPotatoRole : RoleBase
{
    public override CustomRoles Role => CustomRoles.HotPotatoRole;
    public override CustomRoles ThisRoleBase => CustomRoles.Impostor;
    public override Custom_RoleType ThisRoleType => Custom_RoleType.None;
    public override bool IsDesyncRole => false;

    private float Timer;
    private int LastTimerDisplay;
    private bool TimerInitialized;
    private bool Expired;

    public override void Add(byte playerId)
    {
        Timer = HotPotatoMode.DeathCountdown.GetFloat();
        LastTimerDisplay = Mathf.CeilToInt(Timer);
        TimerInitialized = true;
        Expired = false;

        var player = playerId.GetPlayer();
        if (player != null)
        {
            NotifyRoles(SpecifyTarget: player);
        }
    }

    public override void ApplyGameOptions(IGameOptions opt, byte playerId)
    {
        opt.SetVision(true);
    }

    public override bool HasTasks(NetworkedPlayerInfo player, CustomRoles role, bool ForRecompute) => false;

    public override bool CanUseKillButton(PlayerControl pc) => pc.IsAlive();

    public override bool CanUseSabotage(PlayerControl pc) => false;

    public override bool CanUseImpostorVentButton(PlayerControl pc) => false;

    public override bool OnCheckReportDeadBody(PlayerControl reporter, NetworkedPlayerInfo deadBody, PlayerControl killer) => false;

    public override void OnFixedUpdate(PlayerControl player, bool lowLoad, long nowTime, int timerLowLoad)
    {
        if (!TimerInitialized || Expired || !player.IsAlive()) return;
        if (!Main.IntroDestroyed) return;
        if (GameStates.IsMeeting) return;
        if (GameModeBase.GetGameMode().GetGameModeClass().TimeEnded) return;

        Timer -= Time.fixedDeltaTime;
        if (Timer <= 0f)
        {
            Timer = -1f;
            Expired = true;
            NotifyRoles(SpecifyTarget: player);
            HotPotatoMode.OnHotPotatoExpired(player);
            return;
        }

        var display = Mathf.CeilToInt(Timer);
        if (display == LastTimerDisplay) return;

        LastTimerDisplay = display;
        SendTimerRPC();
        NotifyRoles(SpecifyTarget: player);
    }

    public override bool OnCheckMurderAsKiller(PlayerControl killer, PlayerControl target)
    {
        if (killer == null || target == null) return false;
        if (!killer.IsAlive() || !target.IsAlive()) return false;
        if (!target.Is(CustomRoles.ColdPotato)) return false;
        if (target.inVent || target.walkingToVent || target.MyPhysics.Animations.IsPlayingEnterVentAnimation()) return false;

        HotPotatoMode.TransferHotPotato(killer, target);
        return false;
    }

    public float RemainingTime => Timer;

    public void SetTimer(float timer)
    {
        Timer = timer;
        LastTimerDisplay = Mathf.CeilToInt(Timer);
        TimerInitialized = true;
        Expired = false;
        SendTimerRPC();
    }

    private void SendTimerRPC()
    {
        if (!AmongUsClient.Instance.AmHost) return;

        var writer = MessageWriter.Get(SendOption.Reliable);
        writer.Write(Timer);
        RpcUtils.LateBroadcastReliableMessage(new RpcSyncRoleSkill(PlayerControl.LocalPlayer.NetId, _Player.NetId, writer));
    }

    public override void ReceiveRPC(MessageReader reader, PlayerControl pc)
    {
        Timer = reader.ReadSingle();
        LastTimerDisplay = Mathf.CeilToInt(Timer);
        TimerInitialized = true;
    }

    public override string GetProgressText(byte playerId, bool comms)
    {
        var player = playerId.GetPlayer();
        if (player == null || !player.IsAlive() || Timer <= 0f) return string.Empty;
        return ColorString(GetRoleColor(CustomRoles.HotPotatoRole), $"({Mathf.CeilToInt(Timer)}s)");
    }

    public override void SetAbilityButtonText(HudManager hud, byte playerId)
    {
        hud.KillButton?.OverrideText(GetString("HotPotatoRoleButtonText"));
    }

    public override bool KnowRoleTarget(PlayerControl seer, PlayerControl target) => true;

    public override string PlayerKnowTargetColor(PlayerControl seer, PlayerControl target) => Main.roleColors[target.GetCustomRole()];
}

public class ColdPotato : RoleBase
{
    public override CustomRoles Role => CustomRoles.ColdPotato;
    public override CustomRoles ThisRoleBase => CustomRoles.Engineer;
    public override Custom_RoleType ThisRoleType => Custom_RoleType.None;
    public override bool IsDesyncRole => false;

    public override void Add(byte playerId)
    {
        playerId.SetAbilityUseLimit(HotPotatoMode.ColdPotatoVentCount.GetInt());
    }

    public override void ApplyGameOptions(IGameOptions opt, byte playerId)
    {
        opt.SetVision(false);
        AURoleOptions.EngineerCooldown = HotPotatoMode.ColdPotatoVentCooldown.GetFloat();
        AURoleOptions.EngineerInVentMaxTime = HotPotatoMode.ColdPotatoVentMaxTime.GetFloat();
    }

    public override bool HasTasks(NetworkedPlayerInfo player, CustomRoles role, bool ForRecompute) => false;

    public override bool CanUseKillButton(PlayerControl pc) => false;

    public override bool CanUseSabotage(PlayerControl pc) => false;

    public override bool BlockMoveInVent(PlayerControl pc) => pc.GetAbilityUseLimit() < 1;

    public override void OnEnterVent(PlayerControl pc, Vent vent)
    {
        if (pc.GetAbilityUseLimit() > 0)
        {
            pc.RpcRemoveAbilityUse();
            NotifyRoles(SpecifyTarget: pc);
        }
        else
        {
            pc.MyPhysics?.RpcBootFromVent(vent.Id);
        }
    }

    public override bool OnCheckReportDeadBody(PlayerControl reporter, NetworkedPlayerInfo deadBody, PlayerControl killer) => false;

    public override string GetProgressText(byte playerId, bool comms)
    {
        var max = HotPotatoMode.ColdPotatoVentCount.GetInt();
        if (max <= 0) return string.Empty;

        var player = playerId.GetPlayer();
        if (player == null || !player.IsAlive()) return string.Empty;

        return ColorString(GetRoleColor(CustomRoles.ColdPotato), $"({Mathf.RoundToInt(playerId.GetAbilityUseLimit())}/{max})");
    }

    public override void SetAbilityButtonText(HudManager hud, byte playerId)
    {
        hud.AbilityButton?.SetUsesRemaining((int)playerId.GetAbilityUseLimit());
    }

    public override bool KnowRoleTarget(PlayerControl seer, PlayerControl target) => true;

    public override string PlayerKnowTargetColor(PlayerControl seer, PlayerControl target) => Main.roleColors[target.GetCustomRole()];
}

[HarmonyPatch(typeof(KillOverlay), nameof(KillOverlay.ShowKillAnimation), new[] { typeof(NetworkedPlayerInfo), typeof(NetworkedPlayerInfo) })]
class HotPotatoKillOverlayPatch
{
    public static bool Prefix(NetworkedPlayerInfo killer, NetworkedPlayerInfo victim)
    {
        if (GameModeBase.GetGameMode() is not (CustomGameMode.HotPotato or CustomGameMode.Kaiyuan)) return true;
        if (killer == null || victim == null) return true;

        // The Hot Potato timer kills its holder as a self-murder. The game's
        // kill overlay tries to resolve the local player's cosmetic skin for
        // that case and throws; the death itself still needs to go through.
        return killer.PlayerId != victim.PlayerId;
    }
}
