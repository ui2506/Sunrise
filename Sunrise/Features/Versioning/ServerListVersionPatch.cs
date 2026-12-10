using HarmonyLib;

namespace Sunrise.Features.Versioning;

[HarmonyPatch(typeof(ServerConsole), nameof(ServerConsole.RefreshServerNameSafe))]
internal static class ServerListVersionPatch
{
    internal static string Tag = string.Empty;

    static void Postfix(ref string __result) => __result += Tag;
}
