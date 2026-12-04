using Verse;

namespace Multiplayer.Client;

internal static class HskBattleEligibility
{
    // Creepjoiners require the request used by the Anomaly join event.
    internal static bool SupportsOrdinaryGeneration(PawnKindDef kind) => kind is not CreepJoinerFormKindDef;
}
