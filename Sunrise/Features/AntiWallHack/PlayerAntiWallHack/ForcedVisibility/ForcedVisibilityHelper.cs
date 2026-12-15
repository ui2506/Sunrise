using LabApi.Features.Wrappers;
using PlayerRoles;
using PlayerRoles.FirstPersonControl;
using PlayerRoles.PlayableScps.Scp049;
using PlayerRoles.PlayableScps.Scp049.Zombies;
using PlayerRoles.PlayableScps.Scp096;
using PlayerRoles.PlayableScps.Scp106;
using PlayerRoles.PlayableScps.Scp173;
using PlayerRoles.PlayableScps.Scp939;
using PlayerRoles.PlayableScps.Scp939.Mimicry;
using PlayerRoles.PlayableScps.Scp953;
using PlayerRoles.PlayableScps.Scp953.Disguises;
using PlayerRoles.Subroutines;
using System.Diagnostics.CodeAnalysis;

namespace Sunrise.Features.AntiWallHack.PlayerAntiWallHack.ForcedVisibility;

internal static class ForcedVisibilityHelper
{
    public static void Clear()
    {
        SubroutineCache<Scp049SenseAbility>.Clear();
        SubroutineCache<Scp096TargetsTracker>.Clear();
        SubroutineCache<Scp939FocusAbility>.Clear();
        SubroutineCache<EnvironmentalMimicry>.Clear();
    }

    public static bool IsExceptionalObserver(IFpcRole observerRole, Player target)
    {
        switch (observerRole)
        {
            case Scp049Role scp049:
                if (SubroutineCache<Scp049SenseAbility>.Get(scp049) is { HasTarget: true } sense)
                    return sense.Target == target.ReferenceHub;

                return false;

            case Scp096Role { StateController.RageState: Scp096RageState.Enraged } scp096:
                if (SubroutineCache<Scp096TargetsTracker>.Get(scp096)?.Targets.Contains(target.ReferenceHub) == true)
                    return true;

                return false;

            default:
                return false;
        }
    }

    public static float GetForcedVisibility(Player player, IFpcRole role, Item? currentItem) => role switch
    {
        Scp953Role scp953 => Get953Visibility(player, scp953, currentItem),
        Scp939Role scp939 => Get939Visibility(scp939),
        Scp096Role scp096 => Get096Visibility(scp096),
        Scp106Role scp106 => Get106Visibility(scp106),
        Scp049Role or Scp173Role or ZombieRole => 100, // Those guys can be heard from more then 36m away

        HumanRole humanRole => GetHumanVisibility(player, humanRole, currentItem),
        _ => 12,
    };

    static float Get953Visibility(Player player, Scp953Role scp953, Item? currentItem)
    {
        if (!scp953.FullyDisguised || scp953.TargetDisguiseSafe is not Scp953RoleDisguise disguise)
            return 35;

        // The disguise supplies the role type. Movement and inventory still belong to SCP-953.
        switch (disguise.TargetRole)
        {
            case RoleTypeId.Scp049:
            case RoleTypeId.Scp0492:
            case RoleTypeId.Scp173:
                return 100;

            case RoleTypeId.Scp096:
                return 55;

            case RoleTypeId.Scp106:
                return Get106Visibility(scp953);

            case RoleTypeId.Scp939:
                return Get939Visibility(scp953);

            default:
                return disguise.TargetRole.IsHuman() 
                    ? GetHumanVisibility(player, scp953, currentItem) 
                    : 12;
        }
    }

    static float Get939Visibility(IFpcRole role)
    {
        // breathe - 15
        // breathe when lunging - 7
        // jump 30
        // sprint >50

        if (GetMovementInfo(role, out bool isJumping) == MovementState.Sprinting)
            return 100;

        if (isJumping)
            return 30;

        if (role is Scp939Role scp939)
        {
            if (SubroutineCache<EnvironmentalMimicry>.Get(scp939) is { Cooldown.IsReady: false })
                return 30;

            if (SubroutineCache<Scp939FocusAbility>.Get(scp939) is { TargetState: true })
                return 7;
        }

        return 15;
    }

    static float Get096Visibility(Scp096Role scp096)
    {
        if (scp096.StateController.RageState == Scp096RageState.Enraged)
            return 65;

        if (scp096.StateController.AbilityState == Scp096AbilityState.TryingNotToCry)
            return 5;

        return 55;
    }

    static float Get106Visibility(IFpcRole role)
    {
        // breathe - 7
        // move - 33
        // jump - 33

        float result = GetMovementInfo(role, out bool isJumping) switch
        {
            MovementState.Walking => 33,
            _ => 7,
        };

        if (isJumping)
            result = Mathf.Max(result, 33);

        return result;
    }

    static float GetHumanVisibility(Player player, IFpcRole role, Item? currentItem)
    {
        float result = GetMovementInfo(role, out bool isJumping) switch
        {
            MovementState.Sprinting => 16,
            MovementState.Walking => 8,
            _ => 0,
        };

        if (player.VoiceModule?.ServerIsSending == true)
            result = Mathf.Max(result, 22);
        else if (isJumping)
            result = Mathf.Max(result, 8);

        result = Mathf.Max(result, ItemVisibilityHelper.GetVisibilityRange(currentItem));

        return result;
    }

    static MovementState GetMovementInfo(IFpcRole fpcRole, out bool isJumping)
    {
        FirstPersonMovementModule movementModule = fpcRole.FpcModule;

        isJumping = movementModule.Motor.JumpController.IsJumping;

        return movementModule.CurrentMovementState switch
        {
            PlayerMovementState.Walking => movementModule.Motor.Velocity == Vector3.zero ? MovementState.Stationary : MovementState.Walking,
            _ => (MovementState)movementModule.CurrentMovementState,
        };
    }

    [SuppressMessage("ReSharper", "UnusedMember.Local")]
    enum MovementState
    {
        Crouching,
        Sneaking,
        Walking,
        Sprinting,
        Stationary,
    }

    static class SubroutineCache<T> where T : SubroutineBase
    {
        static readonly Dictionary<ISubroutinedRole, T?> Cache = [];

        public static T? Get(ISubroutinedRole role)
        {
            if (!Cache.TryGetValue(role, out T? subroutine))
            {
                role.SubroutineModule.TryGetSubroutine(out subroutine);
                Cache[role] = subroutine;
            }

            return subroutine;
        }

        public static void Clear() => Cache.Clear();
    }
}
