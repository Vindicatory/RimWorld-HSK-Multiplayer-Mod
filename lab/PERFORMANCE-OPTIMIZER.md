# Performance Optimizer multiplayer audit

The HSK 1.5 assembly contains 40 concrete subclasses of `PerformanceOptimizer.Optimization`. Multiplayer permits two. Both preserve the user's setting. The lab reads the installed DLL metadata and writes explicit disabled settings for every other option, including entries added by another mod. Preflight writes the host and client states to `optimizer-audit.tsv` and rejects unsafe settings or a DLL whose SHA-256 differs from the reviewed build.

The multiplayer client also enforces the allowlist when Performance Optimizer applies or resets its settings. It blocks the startup overview letter and removes the optimizer's unconditional Allow Tool exception handler. Its mod initialization, key preference loading, and cache cleanup hooks remain available for the permitted options.

| Option class suffix | Multiplayer | Reviewed behavior |
| --- | --- | --- |
| `PlantFallColors_GetFallColorFactor` | Allow | Caches the shader's seasonal tint. Its game callers set shader values or print debug output. |
| `WindManager_WindManagerTick` | Allow | Skips the shader update when plant sway is off. The branch runs after the wind speed and wind source calculations used by the simulation. |
| `Building_Door_CheckClearReachabilityCacheBecauseOpenedOrClosed` | Block | Throttles reachability invalidation when doors change. |
| `JobGiver_ConfigurableHostilityResponse` | Block | Suppresses job evaluation based on the last local call. |
| `Plant_TickLong` | Block | Skips plant updates and rewrites growth, aging, and deterioration intervals. |
| `Precept_RoleMulti_RecacheActivity` | Block | Delays recalculation of multi-pawn role activity. |
| `Precept_RoleSingle_RecacheActivity` | Block | Delays recalculation of single-pawn role activity. |
| `ForbidUtility_IsForbidden` | Block | Shares cached forbidden status with job validity checks. |
| `FormCaravanComp_AnyActiveThreatNow` | Block | Caches a threat query used by caravan formation. |
| `Frame_WorkToBuild` | Block | Caches construction work, which is also read by interface code. |
| `GenCelestial_CurCelestialSunGlow` | Block | Caches light used by the simulation as well as drawing. |
| `HediffDef_PossibleToDevelopImmunityNaturally` | Block | Replaces a shared medical definition query with a cache. |
| `IdeoBuildingPresenceDemand_BuildingPresent` | Block | Replaces detection of ideology building requirements. |
| `IdeoUtility_GetStyleDominance` | Block | Caches ideology dominance used outside rendering. |
| `MentalBreaker_BreakThresholdExtreme` | Block | Shares a mental break threshold cache between UI and pawn ticks. |
| `MentalBreaker_BreakThresholdMajor` | Block | Shares a mental break threshold cache between UI and pawn ticks. |
| `MentalBreaker_BreakThresholdMinor` | Block | Shares a mental break threshold cache between UI and pawn ticks. |
| `Need_Beauty_CurrentInstantBeauty` | Block | Caches a value used by pawn needs. |
| `PawnUtility_IsInvisible` | Block | Caches visibility used by targeting and UI. |
| `PawnUtility_IsTeetotaler` | Block | Caches the drug policy query, which can have chance-based precepts. |
| `Pawn_InteractionsTracker_CurrentSocialMode` | Block | Caches the social mode used to choose interactions. |
| `QuestUtility_IsQuestLodger` | Block | Caches quest status used by pawn and quest rules. |
| `SkillRecord_LearnRateFactor` | Block | Caches a skill gain multiplier shared by tooltips and training. |
| `StatWorker_MarketValue_CalculableRecipe` | Block | Replaces a shared market value calculation input. |
| `ThoughtHandler_TotalMoodOffset` | Block | Caches a value used in pawn mood updates and inspiration eligibility. |
| `WorldGrid_LongLatOf` | Block | Replaces a shared world coordinate query with a cache. |
| `FasterGetCompReplacement` | Block | Rewrites component lookups across the game and mods. |
| `PawnCollisionPosOffsetFor` | Block | Caches a pawn position calculation shared across callers. |
| `Pawn_DrawPos` | Block | Has an interface-driven cache scope around a shared position getter. |
| `BuildCopyCommandUtility_FindAllowedDesignator` | Block | Caches the designator selected for build-copy commands. |
| `Designator_CreateReverseDesignationGizmo` | Block | Caches commands and their local targets. |
| `InspectGizmoGrid_DrawInspectGizmoGridFor` | Block | Reuses gizmos and changes command processing. |
| `AlertsReadoutOnGUI_Prefix` | Block | Replaces alert interaction as well as rendering. |
| `DoPlaySettings_DoPlaySettings` | Block | Replaces play controls and handles shortcuts when hidden. |
| `DoPlaySettings_DoTimespeedControls` | Block | Replaces time controls. Its two subordinate flags can enable the patch independently of the main flag. |
| `MainButtonsRoot_DoButtons` | Block | Skips interface controls and optionally patches another mod's control bars. |
| `ResourceReadoutOnGUI` | Block | Skips a resource panel that also handles clicks. |
| `UIToggle` | Block | Hooks map input and changes the activation of other UI patches. |
| `DisableSounds_Update` | Block | Suppresses shared sound entry points whose full gameplay call paths were outside the renderer-only allowance. |
| `Watcher` | Block | Its development hooks include suppression of forced normal game speed. |

The class prefix is `PerformanceOptimizer.Optimization_` except for `PerformanceOptimizer.Watcher`. A change to the DLL requires another review of the affected code before either graphics option can be carried forward.

The prepared profile also contained a legacy `Building_Door_DoorRotationAt` setting. The audit lists it as a settings-only entry and the launcher disables it.
