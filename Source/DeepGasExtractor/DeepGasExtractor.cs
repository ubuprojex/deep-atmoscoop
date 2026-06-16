using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Data.ScriptableObject;
using Game;
using Game.CompanyScripts;
using Game.Info;
using Game.ObjectInfoDataScripts;
using Game.UI.Windows.Elements.ObjectInfoElements;
using HarmonyLib;
using Manager;
using ScriptableObjectScripts;

namespace DeepGasExtractor
{
    using EResourceState = RowResourcesData.EResourceState;
    using ResourceBalance = Extensions.MyExtensions.ResourceBalance;
    using ResourceStorageType = Extensions.MyExtensions.ResourceStorageType;

    /// <summary>
    /// The Deep Gas Extractor (id_facility_deep_atmoscoop) is registered by Teddit as a REAL
    /// OrbitalGasExtractorFacility, so the game drives it exactly like the vanilla atmoscoop
    /// (build_space_atmoscoop): pressure-scaled throughput, scoops every atmospheric gas in proportion to
    /// its mass share, depletes the body's gas reserve, routes the haul to orbital storage. This file adds
    /// the only two things the data model can't:
    ///
    ///   1. <see cref="CopyExtractorFields"/> — Teddit's FacilityCreator doesn't parse the
    ///      OrbitalGasExtractorField* descriptor fields, so on our descriptor they'd default to 0 and the
    ///      game would compute zero throughput. A one-shot poll on ObjectInfoManager.Update copies those
    ///      fields (min/max extract rate, pressure thresholds) from the vanilla atmoscoop descriptor onto
    ///      ours, so the building is a valid extractor.
    ///
    ///   2. <see cref="NitrogenWeightPatch"/> — a prefix on ObjectInfoData.UpdateMiningOrbitalGasExtractor
    ///      that, ONLY for our descriptor, multiplies nitrogen's weight in the proportional gas-extraction
    ///      split by [DeepAtmoscoop] NitrogenWeight and renormalises (and applies ThroughputMultiplier to
    ///      the budget). The vanilla split is by raw mass share, so on a giant that's ~99% He/H it pulls
    ///      almost no nitrogen; weighting nitrogen up turns the giants into a viable nitrogen source while
    ///      still scooping the other gases as byproducts.
    /// </summary>
    [HarmonyPatch(typeof(ObjectInfoManager), "Update")]
    internal static class DeepGasExtractorFieldCopy
    {
        private static bool _applied;

        private static void Postfix()
        {
            if (_applied)
                return;

            var ours = FindDescriptor(Plugin.DeepAtmoscoopFacilityId);
            var vanilla = FindDescriptor(Plugin.VanillaAtmoscoopFacilityId);
            if (ours == null || vanilla == null)
                return; // Teddit hasn't created ours yet (or the base scoop is missing) — retry next frame.

            _applied = true;
            CopyExtractorFields(vanilla, ours);
        }

        private static FacilityBaseDescriptor FindDescriptor(string id)
        {
            if (string.IsNullOrEmpty(id))
                return null;
            var list = SerializedMonoBehaviourSingleton<AllScriptableObjectManager>.Instance?.AllFacility?.List;
            if (list == null)
                return null;
            foreach (var d in list)
                if (d != null && string.Equals(d.ID, id, StringComparison.Ordinal))
                    return d;
            return null;
        }

        /// <summary>
        /// Copy every instance field whose name mentions the orbital gas extractor (min/max extract rate,
        /// min/max pressure to extract) from the vanilla atmoscoop descriptor to ours. Done by reflection
        /// over serialized fields so it survives whether the game exposes them as fields or auto-properties,
        /// and picks up any related field we didn't enumerate by hand.
        /// </summary>
        private static void CopyExtractorFields(FacilityBaseDescriptor from, FacilityBaseDescriptor to)
        {
            try
            {
                // NOTE: we copy these fields so the building is a valid OrbitalGasExtractorFacility and so
                // the game's efficiency/UI calc has sane numbers — but they do NOT drive the actual
                // extraction volume. Empirically the `power` the game passes to UpdateMiningOrbitalGasExtractor
                // is specialAbilityParameter (~0.1), NOT OrbitalGasExtractorGetResourceEfficiency, so scaling
                // these ExtractRate fields had zero effect on mining. ThroughputMultiplier is therefore
                // applied in NitrogenWeightPatch (on the budget) instead, where it actually controls volume.
                int copied = 0;
                for (var t = typeof(FacilityBaseDescriptor); t != null && t != typeof(object); t = t.BaseType)
                {
                    foreach (var f in t.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
                    {
                        if (f.Name.IndexOf("OrbitalGasExtractor", StringComparison.OrdinalIgnoreCase) < 0)
                            continue;
                        var val = f.GetValue(from);
                        f.SetValue(to, val);
                        copied++;
                        if (Plugin.VerboseLogging.Value)
                            Plugin.Log.LogInfo($"[DeepGasExtractor] copied {f.Name} = {val} from {from.ID} to {to.ID}");
                    }
                }
                Plugin.Log.LogInfo($"[DeepGasExtractor] copied {copied} OrbitalGasExtractor field(s) from {from.ID} to {to.ID}. "
                                   + (copied == 0 ? "WARNING: none found — the Deep Gas Extractor may extract nothing." : "Building is a valid orbital extractor."));
            }
            catch (Exception ex)
            {
                Plugin.Log.LogWarning($"[DeepGasExtractor] field copy failed: {ex.Message}");
            }
        }
    }

    /// <summary>
    /// Prefix on the orbital gas extraction. For the Deep Gas Extractor descriptor only, re-runs the vanilla
    /// extraction with nitrogen's weight in the mass-share split multiplied by NitrogenWeight (renormalised
    /// across all gases) and the budget scaled by ThroughputMultiplier, then returns false to skip the
    /// original. Any other extractor (the vanilla scoop) falls straight through to the original method.
    /// </summary>
    [HarmonyPatch(typeof(ObjectInfoData), "UpdateMiningOrbitalGasExtractor")]
    internal static class NitrogenWeightPatch
    {
        // ObjectInfoData.company is private; read it via reflection and cast to Company.
        private static readonly FieldInfo CompanyField =
            typeof(ObjectInfoData).GetField("company", BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance);

        private static bool Prefix(ObjectInfoData __instance, double days, double power,
                                   FacilityBaseDescriptor fbd, ResourceBalance resourceBalance, bool fakeMining)
        {
            // Not ours, or weighting disabled → let the game run the normal atmoscoop logic.
            if (!Plugin.DeepAtmoscoopEnabled.Value || fbd == null
                || !string.Equals(fbd.ID, Plugin.DeepAtmoscoopFacilityId, StringComparison.Ordinal))
                return true;

            var objectInfo = __instance.ObjectInfo;
            var company = CompanyField?.GetValue(__instance) as Company;
            if (objectInfo == null || company == null || !objectInfo.CanMineResources)
                return true; // missing prerequisites — fall back to vanilla rather than risk diverging.

            float weight = Plugin.NitrogenWeight.Value;
            if (weight < 1f) weight = 1f;

            var gas = __instance.GetResourcesDepositsSortedByExplorationLevelAndMiningFactorForOrbitalGas();
            if (gas == null)
                return false;

            // Pass 1: total gas mass per resource, and the WEIGHTED grand total (nitrogen counted ×weight).
            var massByResource = new Dictionary<ResourceDefinition, double>();
            foreach (var r in gas)
            {
                if (r.ObservedData.ResourceState != EResourceState.Gas)
                    continue;
                massByResource.TryGetValue(r.ResourceType, out var m);
                massByResource[r.ResourceType] = m + r.ObservedData.Value;
            }

            double weightedTotal = 0.0;
            foreach (var kv in massByResource)
                weightedTotal += kv.Value * WeightFor(kv.Key, weight);
            if (weightedTotal <= 0.0)
                return false; // nothing to scoop

            // The game passes `power` ≈ specialAbilityParameter (the pressure-scaled efficiency only feeds
            // the UI), so scaling the descriptor does nothing — apply the throughput multiplier here, on
            // the actual extraction budget, where it controls volume.
            float throughput = Plugin.ThroughputMultiplier.Value;
            if (throughput <= 0f) throughput = 1f;
            double budget = days * power * throughput;
            float bonus = company.BonusController.GetBonus(EBonus.MiningEfficiency);

            // Pass 2: extract each gas by its WEIGHTED, renormalised share. Mirrors the vanilla method
            // (deplete reserve, route to orbital storage, record the balance) — only the share + budget scale.
            foreach (var r in gas)
            {
                if (r.ObservedData.ResourceState != EResourceState.Gas)
                    continue;

                double w = massByResource[r.ResourceType] * WeightFor(r.ResourceType, weight);
                double share = w / weightedTotal;
                double mined = Math.Min(
                    share * budget * bonus * company.BonusController.GetBonus(EBonus.MiningEfficiency, r.ResourceType),
                    r.ObservedData.Value);
                if (mined <= 0.0)
                    continue;

                if (!fakeMining)
                {
                    var storage = objectInfo.LowOrbitCustom?.GetObjectInfo()?.GetObjectInfoData(company);
                    var storeRow = storage?.ListRowResourcesData?
                        .FirstOrDefault(d => d.ResourcesType == r.ObservedData.ResourcesType);
                    if (storeRow == null)
                    {
                        if (Plugin.VerboseLogging.Value)
                            Plugin.Log.LogWarning($"[DeepGasExtractor] no orbital-storage row for {r.ResourceType?.ID} — skipping {mined:0.###}.");
                        continue;
                    }
                    storeRow.Value += mined;
                    r.ObservedData.Value -= mined;
                }

                resourceBalance.Add(ResourceStorageType.Deposit, r.ResourceType, -mined / days);
                resourceBalance.Add(ResourceStorageType.Storage, r.ResourceType, mined / days);

                if (Plugin.VerboseLogging.Value)
                    Plugin.Log.LogInfo($"[DeepGasExtractor] {objectInfo.ObjectName}: +{mined:0.###} {r.ResourceType?.ID} "
                                       + $"(weighted share {share:P1} of {budget:0.###}/tick)");
            }

            return false; // we handled it
        }

        private static double WeightFor(ResourceDefinition res, float nitrogenWeight)
            => (res != null && string.Equals(res.ID, Plugin.NitrogenResourceId, StringComparison.Ordinal))
                ? nitrogenWeight
                : 1.0;
    }
}
