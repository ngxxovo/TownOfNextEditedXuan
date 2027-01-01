using AmongUs.GameOptions;
using System;
using System.Collections.Generic;
using TONE.Modules;
using TONE.Roles.AddOns.Common;
using TONE.Roles.Core;
using static TONE.Options;
using static TONE.Translator;

namespace TONE.Roles.Neutral;

internal class Nian : RoleBase
{
    //===========================SETUP================================\\
    public override CustomRoles Role => CustomRoles.Nian;
    private const int Id = 35100;
    public static bool HasEnabled => CustomRoleManager.HasEnabled(CustomRoles.Nian);
    public override bool IsDesyncRole => true;
    public override CustomRoles ThisRoleBase => CustomRoles.Shapeshifter;
    public override Custom_RoleType ThisRoleType => Custom_RoleType.NeutralKilling;
    //==================================================================\\

    private static OptionItem RoarRange;
    private static OptionItem KillCount;
    private static OptionItem RoarCooldown;

    private readonly static Dictionary<byte, int> StunCounts = [];

    public override void SetupCustomOption()
    {
        SetupSingleRoleOptions(Id, TabGroup.NeutralRoles, CustomRoles.Nian, 1, zeroOne: false);
        RoarRange = FloatOptionItem.Create(Id + 10, "Nian_RoarRange", new(0.5f, 3f, 0.5f), 2f, TabGroup.NeutralRoles, false)
            .SetParent(CustomRoleSpawnChances[CustomRoles.Nian])
            .SetValueFormat(OptionFormat.Multiplier);
        KillCount = IntegerOptionItem.Create(Id + 11, "Nian_KillCount", new(2, 5, 1), 3, TabGroup.NeutralRoles, false)
            .SetParent(CustomRoleSpawnChances[CustomRoles.Nian]);
        RoarCooldown = FloatOptionItem.Create(Id + 12, "Nian_RoarCooldown", new(1f, 99f, 1f), 15f, TabGroup.NeutralRoles, false)
            .SetParent(CustomRoleSpawnChances[CustomRoles.Nian])
            .SetValueFormat(OptionFormat.Seconds);
    }

    public override void Init()
    {
        StunCounts.Clear();
    }

    public override bool CanUseKillButton(PlayerControl pc) => false;
    public override bool CanUseImpostorVentButton(PlayerControl pc) => pc.IsAlive();

    public override void ApplyGameOptions(IGameOptions opt, byte playerId)
    {
        opt.SetVision(true);
        AURoleOptions.ShapeshifterCooldown = RoarCooldown.GetFloat();
        AURoleOptions.ShapeshifterDuration = 1f;
        AURoleOptions.ShapeshifterLeaveSkin = false;
    }

    public override bool OnCheckShapeshift(PlayerControl shapeshifter, PlayerControl target, ref bool resetCooldown, ref bool shouldAnimate)
    {
        shouldAnimate = false;
        return false;
    }

    public override void UnShapeShiftButton(PlayerControl pc)
    {
        if (pc == null || !pc.IsAlive() || !AmongUsClient.Instance.AmHost) return;

        float range = ExtendedPlayerControl.GetKillDistances(pc.Is(Reach.IsReach), 2) * RoarRange.GetFloat();
        int required = KillCount.GetInt();
        var position = pc.GetCustomPosition();
        var summaries = new List<string>();
        int affected = 0;

        foreach (var target in Main.EnumerateAlivePlayerControls())
        {
            if (target.PlayerId == pc.PlayerId) continue;
            if (Utils.GetDistance(position, target.GetCustomPosition()) > range) continue;

            affected++;
            StunCounts.TryGetValue(target.PlayerId, out var count);
            count = Math.Min(count + 1, required);
            StunCounts[target.PlayerId] = count;

            target.Notify(string.Format(GetString("Nian_StunNotify"), count, required), 2f);
            summaries.Add($"{target.GetRealName()} {count}/{required}");

            if (count >= required && pc.RpcCheckAndMurder(target, true))
            {
                target.SetDeathReason(PlayerState.DeathReason.Intimidated);
                target.RpcMurderPlayer(target);
                target.SetRealKiller(pc);
                StunCounts.Remove(target.PlayerId);
            }
        }

        if (affected > 0)
        {
            string message = string.Format(GetString("Nian_RoarUsed"), affected);
            if (summaries.Count > 0) message += "\n" + string.Join(", ", summaries);
            pc.Notify(message, 4f);
        }
        else
        {
            pc.Notify(GetString("Nian_RoarNoTargets"), 2f);
        }
    }

    public override void SetAbilityButtonText(HudManager hud, byte playerId)
    {
        hud.AbilityButton?.OverrideText(GetString("Nian_RoarButtonText"));
    }
}
