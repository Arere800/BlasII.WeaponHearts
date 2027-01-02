using BlasII.ModdingAPI;
using BlasII.ModdingAPI.Persistence;
using BlasII.WeaponHearts.Data;
using BlasII.WeaponHearts.Effects;
using BlasII.WeaponHearts.UI;
using BlasII.WeaponHearts.World;
using System.Collections.Generic;

namespace BlasII.WeaponHearts;

/// <summary>
/// Mod principal: corazones al estilo de Blasphemous 1 para cada arma
/// </summary>
public class WeaponHearts : BlasIIMod, ISlotPersistentMod<HeartsSaveData>
{
    internal WeaponHearts() : base(ModInfo.MOD_ID, ModInfo.MOD_NAME, ModInfo.MOD_AUTHOR, ModInfo.MOD_VERSION) { }

    internal HeartsMenu Menu { get; } = new();

    internal HeartsConfig Config { get; private set; }

    protected override void OnInitialize()
    {
        Config = ConfigHandler.Load<HeartsConfig>();
        LocalizationHandler.RegisterDefaultLanguage("en");
        ModLog.Info($"Weapon Hearts {ModInfo.MOD_VERSION} cargado");
    }

    protected override void OnUpdate()
    {
        Menu.Update();
        HeartEffects.Update();
        DashMomentum.Update();
        MeaCulpaPact.Update();
        MotionInputs.Update();
        RootsWave.Update();
        PrieDieuFigure.Update();
    }

    protected override void OnSceneLoaded(string sceneName)
    {
        Menu.OnSceneChanged();
        PrieDieuFigure.OnSceneLoaded();
        RootsWave.OnSceneLoaded();
    }

    // ---------- Guardado con la partida ----------

    public HeartsSaveData SaveSlot()
    {
        return new HeartsSaveData { Equipped = new Dictionary<string, string>(Menu.Equipped) };
    }

    public void LoadSlot(HeartsSaveData data)
    {
        Menu.SetEquipped(data?.Equipped);
    }

    public void ResetSlot()
    {
        Menu.SetEquipped(null);
    }
}
