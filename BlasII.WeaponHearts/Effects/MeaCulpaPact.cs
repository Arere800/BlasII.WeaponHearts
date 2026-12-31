using HarmonyLib;
using Il2CppLightbug.Kinematic2D.Implementation;
using Il2CppTGK.Game;
using Il2CppTGK.Game.Components.Attack;
using UnityEngine;

namespace BlasII.WeaponHearts.Effects;

/// <summary>
/// Efectos sobre el Pacto Culposo de Mea Culpa (internamente "modo berserk"):
/// - PactParry: permite hacer parry durante el pacto (el juego apaga el parry mientras dura)
/// - PactDuration: cambia la duracion del pacto (el juego trae 10 segundos)
/// </summary>
internal static class MeaCulpaPact
{
    /// <summary>Permitir el parry durante el pacto</summary>
    public static bool ParryEnabled;

    /// <summary>Duracion del pacto en segundos (0 = la del juego)</summary>
    public static float Duration;

    private const float SEARCH_INTERVAL = 1f;

    private static GameObject _player;
    private static float _searchLeft;
    private static MeaCulpaBerserkModeActivator _pact;
    private static BladeParryAbility _parry;
    private static float _originalDuration = -1;

    public static MeaCulpaBerserkModeActivator Pact => _pact;
    public static BladeParryAbility Parry => _parry;

    /// <summary>True mientras el pacto esta activo</summary>
    public static bool PactActive => _pact != null && _pact.currentState.ToString() == "EXECUTING";

    public static void Update()
    {
        if (!FindComponents())
            return;

        // Duracion: se cambia la del juego y se devuelve la original al quitar el corazon
        if (_originalDuration < 0)
            _originalDuration = _pact.berserkModeDuration;
        float wanted = Duration > 0 ? Duration : _originalDuration;
        if (_pact.berserkModeDuration != wanted)
            _pact.berserkModeDuration = wanted;

        KeepParryEnabled();
    }

    /// <summary>Durante el pacto el juego apaga el parry: se vuelve a encender</summary>
    public static void KeepParryEnabled()
    {
        if (!ParryEnabled || _parry == null || !PactActive)
            return;
        if (!_parry.isEnabled)
            _parry.EnableAbility(true);
    }

    /// <summary>Busca el pacto y el parry de Mea Culpa en el personaje (una vez por personaje)</summary>
    private static bool FindComponents()
    {
        var player = CoreCache.PlayerSpawn?.PlayerInstance;
        if (player == null)
            return false;

        if (_player != null && player.Pointer == _player.Pointer && _pact != null && _parry != null)
            return true;

        _searchLeft -= Time.unscaledDeltaTime;
        if (_player != null && player.Pointer == _player.Pointer && _searchLeft > 0)
            return _pact != null && _parry != null;
        _searchLeft = SEARCH_INTERVAL;

        if (_player == null || player.Pointer != _player.Pointer)
            _originalDuration = -1;
        _player = player;
        _pact = null;
        _parry = null;

        foreach (var component in player.GetComponentsInChildren<Component>(true))
        {
            if (component == null)
                continue;
            var pact = component.TryCast<MeaCulpaBerserkModeActivator>();
            if (pact != null)
            {
                _pact = pact;
                continue;
            }
            var parry = component.TryCast<BladeParryAbility>();
            if (parry != null && parry.transform.parent != null && parry.transform.parent.name.StartsWith("meaculpa"))
                _parry = parry;
        }
        return _pact != null && _parry != null;
    }

    /// <summary>True si 'ability' es el pacto o el parry de Mea Culpa</summary>
    public static bool IsPact(ICharacterAbility ability) =>
        _pact != null && ability != null && ability.Pointer == _pact.Pointer;

    public static bool IsParry(ICharacterAbility ability) =>
        _parry != null && ability != null && ability.Pointer == _parry.Pointer;
}

// El pacto se ejecuta como una habilidad que dura todo el tiempo del pacto, y el juego no deja
// que el parry se ejecute a la vez. Con el corazon equipado se permiten las dos juntas.

[HarmonyPatch(typeof(MeaCulpaBerserkModeActivator), nameof(MeaCulpaBerserkModeActivator.CanBeExecutedConcurrentlyWith))]
class Pact_Concurrent_Patch
{
    public static void Postfix(ICharacterAbility __0, ref bool __result)
    {
        if (MeaCulpaPact.ParryEnabled && MeaCulpaPact.IsParry(__0))
            __result = true;
    }
}

[HarmonyPatch(typeof(BladeParryAbility), nameof(BladeParryAbility.CanBeExecutedConcurrentlyWith))]
class Parry_Concurrent_Patch
{
    public static void Postfix(BladeParryAbility __instance, ICharacterAbility __0, ref bool __result)
    {
        if (MeaCulpaPact.ParryEnabled && __instance.Pointer == (MeaCulpaPact.Parry?.Pointer ?? System.IntPtr.Zero)
            && MeaCulpaPact.IsPact(__0))
            __result = true;
    }
}

// Despues de que el pacto se actualiza (probablemente ahi apaga el parry) se vuelve a encender
[HarmonyPatch(typeof(MeaCulpaBerserkModeActivator), nameof(MeaCulpaBerserkModeActivator.OnUpdate))]
class Pact_Update_Patch
{
    public static void Postfix() => MeaCulpaPact.KeepParryEnabled();
}
