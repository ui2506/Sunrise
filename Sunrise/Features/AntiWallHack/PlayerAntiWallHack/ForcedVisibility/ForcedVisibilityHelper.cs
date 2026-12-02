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
using System.Diagnostics.CodeAnalysis;

namespace Sunrise.Features.AntiWallHack.PlayerAntiWallHack.ForcedVisibility;

internal static class ForcedVisibilityHelper
{
    public static float GetForcedVisibility(Player player, IFpcRole role, Item? currentItem, Scp939FocusAbility? scp939Focus, EnvironmentalMimicry? scp939Mimicry) => role switch
    {
        Scp939Role scp939 => Get939Visibility(scp939, scp939Focus, scp939Mimicry),
        Scp096Role scp096 => Get096Visibility(scp096),
        Scp106Role scp106 => Get106Visibility(scp106),
        Scp049Role or Scp173Role or ZombieRole => 100, // Those guys can be heard from more then 36m away

        HumanRole humanRole => GetHumanVisibility(player, humanRole, currentItem),
        _ => 12,
    };

    static float Get939Visibility(Scp939Role scp939, Scp939FocusAbility? focus, EnvironmentalMimicry? mimicry)
    {
        // breathe - 15
        // breathe when lunging - 7
        // jump 30
        // sprint >50

        float result = GetMovementInfo(scp939, out bool isJumping) switch
        {
            MovementState.Sprinting => 100,
            _ => focus is { TargetState: true } ? 7f : 15f,
        };

        if (isJumping)
            result = Mathf.Max(result, 30);
        else if (mimicry is { Cooldown.IsReady: false })
            result = Mathf.Max(result, 30);

        return result;
    }

    static float Get096Visibility(Scp096Role scp096)
    {
        if (scp096.StateController.RageState == Scp096RageState.Enraged)
            return 65;

        if (scp096.StateController.AbilityState == Scp096AbilityState.TryingNotToCry)
            return 5;

        return 55;
    }

    static float Get106Visibility(Scp106Role scp106)
    {
        // breathe - 7
        // move - 33
        // jump - 33

        float result = GetMovementInfo(scp106, out bool isJumping) switch
        {
            MovementState.Walking => 33,
            _ => 7,
        };

        if (isJumping)
            result = Mathf.Max(result, 33);

        return result;
    }

    static float GetHumanVisibility(Player player, HumanRole humanRole, Item? currentItem)
    {
        float result = GetMovementInfo(humanRole, out bool isJumping) switch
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
}
