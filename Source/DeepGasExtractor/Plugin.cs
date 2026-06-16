using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using System.IO;
using System.Reflection;

namespace DeepGasExtractor
{
    /// <summary>
    /// Deep Gas Extractor — a standalone mod (split out of Ecological Engineering). Registers, via Teddit,
    /// a nitrogen-biased orbital gas extractor (in-game name "Deep Gas Extractor"; internal id
    /// id_facility_deep_atmoscoop) and rebalances the giant planets' atmospheric nitrogen so the ice giants
    /// are the premier source. All behaviour is two Harmony patches in DeepGasExtractor.cs; this plugin just
    /// owns the config and wires Harmony. Depends only on the base game + Teddit (no Ecological Engineering).
    /// </summary>
    [BepInPlugin(PluginGuid, PluginName, PluginVersion)]
    public class Plugin : BaseUnityPlugin
    {
        public const string PluginGuid = "com.solarexpanse.deepgasextractor";
        public const string PluginName = "Deep Gas Extractor";
        public const string PluginVersion = "1.0.0";

        /// <summary>The nitrogen-biased orbital gas extractor (in-game "Deep Gas Extractor"). The internal
        /// id keeps the "atmoscoop" term from the game files — it's only an identifier.</summary>
        public const string DeepAtmoscoopFacilityId = "id_facility_deep_atmoscoop";
        /// <summary>The vanilla atmoscoop we copy throughput (OrbitalGasExtractorField*) values from.</summary>
        public const string VanillaAtmoscoopFacilityId = "build_space_atmoscoop";
        /// <summary>Resource whose share of the orbital-extraction split the Deep Gas Extractor multiplies up.</summary>
        public const string NitrogenResourceId = "id_resource_nitrogen";

        internal static ManualLogSource Log;
        internal static ConfigEntry<bool> VerboseLogging;
        internal static ConfigEntry<bool> DeepAtmoscoopEnabled;
        internal static ConfigEntry<float> NitrogenWeight;
        internal static ConfigEntry<float> ThroughputMultiplier;

        private static ConfigFile PluginConfig;

        private void Awake()
        {
            Log = Logger;

            // Keep the config next to this DLL, in whatever folder BepInEx loaded the plugin from.
            string pluginDir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
            string pluginConfigPath = Path.Combine(pluginDir, "DeepGasExtractor.cfg");
            PluginConfig = new ConfigFile(pluginConfigPath, saveOnInit: true);

            VerboseLogging = PluginConfig.Bind(
                "General", "VerboseLogging", false,
                "Log every per-tick gas extraction (weighted share + amount) and the descriptor field copy. "
                + "Useful for debugging/calibration, noisy otherwise. The one-line 'copied N fields' summary "
                + "is logged regardless.");

            // A real OrbitalGasExtractorFacility (id_facility_deep_atmoscoop) that the game drives exactly
            // like the vanilla atmoscoop, EXCEPT the plugin multiplies nitrogen's weight in the proportional
            // gas-extraction split (DeepGasExtractor.cs). The vanilla scoop splits each gas by its raw mass
            // share, so on a giant that's ~99% helium/hydrogen it pulls almost no nitrogen; weighting nitrogen
            // up turns the giants into a viable nitrogen source while still scooping the other gases as
            // byproducts. The giant nitrogen fractions are set in deposits.yaml (ice giants 4%, Jupiter 0.5%).
            DeepAtmoscoopEnabled = PluginConfig.Bind(
                "DeepAtmoscoop", "Enabled", true,
                "Enable the Deep Gas Extractor's nitrogen weighting. When false the building still works but "
                + "behaves like an ordinary atmoscoop (no nitrogen bias).");
            NitrogenWeight = PluginConfig.Bind(
                "DeepAtmoscoop", "NitrogenWeight", 250f,
                "Multiplier applied to NITROGEN's weight in the orbital-extraction mass-share split "
                + "(then renormalised across all gases). 1 = vanilla atmoscoop behaviour. Because shares "
                + "renormalise, the effective nitrogen share is (rawShare*W)/(rawShare*W + (1-rawShare)). "
                + "With the deposits.yaml giants (ice giants 4% raw, Jupiter 0.5%), at 250 the ice giants "
                + "scoop ~91% nitrogen and Jupiter ~56% — ice giants mine N ~1.64x faster. A HIGHER weight "
                + "raises purity but COMPRESSES the ice-giant lead (everything saturates toward 100%); a "
                + "lower weight widens the lead but lets more helium-3/hydrogen through.");
            ThroughputMultiplier = PluginConfig.Bind(
                "DeepAtmoscoop", "ThroughputMultiplier", 100f,
                "Scales the Deep Gas Extractor's total extraction rate relative to the vanilla atmoscoop. "
                + "1 = identical throughput to the base scoop. Set high (100 default) because the game's "
                + "extraction rate is low for an orbital scoop; the building's build cost is ~10x the base "
                + "atmoscoop to match. Only affects volume; the nitrogen/byproduct split is unchanged. "
                + "(Applied to the actual extraction budget in the prefix — scaling the descriptor's "
                + "ExtractRate fields does nothing, because the game passes power = specialAbilityParameter.)");

            PluginConfig.Save();

            var harmony = new Harmony(PluginGuid);
            harmony.PatchAll();
            Log.LogInfo($"{PluginName} v{PluginVersion} loaded. Config: {pluginConfigPath}");
            foreach (var patched in harmony.GetPatchedMethods())
                Log.LogInfo($"  patched: {patched.DeclaringType?.FullName}.{patched.Name}");
        }
    }
}
