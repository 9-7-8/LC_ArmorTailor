using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

namespace ArmorTailorMod
{
    /// <summary>Armor Tailor: an add-on for Suit Tailor and Company Armor. Recolour every armor item
    /// the way Suit Tailor recolours the suit: an Armor tab next to Suits, two parts per item (main and trim), each with
    /// a pattern, two colours and glow; or "Match my suit". Everyone in the lobby sees your armor in your looks.</summary>
    [BepInPlugin(Guid, Name, Version)]
    [BepInDependency(SuitTailorGuid, "0.6.0")]   // shared textures (TexShare)
    [BepInDependency(CompanyArmorGuid, "0.3.3")]   // Api.LookPixels
    [BepInDependency(LethalConfigSupport.Guid, BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency(LobbyCompat.Guid, BepInDependency.DependencyFlags.SoftDependency)]
    public class Plugin : BaseUnityPlugin
    {
        public const string Guid = "nine78.armortailor", Name = "Armor Tailor", Version = "0.1.3";
        internal const string SuitTailorGuid = "nine78.suittailor", CompanyArmorGuid = "nine78.companyarmor";
        internal const string Description = "Recolour Company Armor's armor like Suit Tailor's suits: an Armor tab with patterns, two colours and glow for each item, or Match my suit.";
        internal static ManualLogSource Log;
        internal static ConfigEntry<bool> ShowOthers, Compress;

        void Awake()
        {
            Log = Logger;
            ShowOthers = Config.Bind("General", "ShowOthersArmorLooks", true,
                "Draw other players' armor in the looks they picked. Off: their armor keeps its own look on your screen (yours still shows yours, to everyone).");
            ShowOthers.SettingChanged += (_, __) => Wearers.SettingChanged();
            Compress = Config.Bind("General", "CompressArmorLooks", false,
                "Keep each painted armor look compressed in graphics memory: about 0.2 MB instead of 1.4 MB. Colours can band slightly on smooth shading, " +
                "so it's off until you've compared the two. Rainbow glows are never compressed. Only your own screen; applies to looks painted after the change.");
            LethalConfigSupport.TryRegister(Config, Description, Log, "General/ShowOthersArmorLooks", "General/CompressArmorLooks");
            LobbyCompat.TryRegister(Log);
            Mine.Load();
            Wearers.Init();
            SuitTailor.TexShare.Arrived += PaintedLook.TextureArrived;
            SuitTailor.Api.AddTab("Armor", ArmorTab.Build);
            new Harmony(Guid).PatchAll(typeof(Wearers));
            var pump = new GameObject("ArmorTailorPump") { hideFlags = HideFlags.HideAndDontSave };
            DontDestroyOnLoad(pump);
            pump.AddComponent<Pump>();
#if DEBUG
            SelfTest.Hook(pump);
#endif
            Log.LogInfo($"{Name} {Version} loaded: {Mine.Set.Items.Count} armor looks of your own");
        }
    }

    /// <summary>The mod's one per-frame hook: paint jobs, and sending your looks a moment after they change.</summary>
    internal class Pump : MonoBehaviour
    {
        void Update() { Slot.PumpAll(); Wearers.Tick(); }
    }
}
