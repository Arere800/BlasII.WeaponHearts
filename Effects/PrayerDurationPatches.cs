using HarmonyLib;
using Il2CppTGK.Game.Components.Misc;
using Il2CppTGK.Game.Components.Projectiles;
using System.Collections.Generic;

namespace BlasII.WeaponHearts.Effects;

/// <summary>
/// Segundos extra para los rezos basados en tiempo (Humeante Corazon de Incienso).
/// Cada rezo guarda su duracion de forma distinta, asi que se ajusta cada uno justo antes de usarse.
/// Se guarda el valor original de cada objeto para poder volver a el si se quita el corazon.
/// </summary>
internal static class PrayerDuration
{
    /// <summary>Segundos extra (0 si no hay ningun objeto que los de)</summary>
    public static float ExtraTime { get; set; }

    private static readonly Dictionary<int, float> _baseValues = new();

    /// <summary>Devuelve la duracion que debe usar el objeto (original + extra)</summary>
    public static float Adjust(int instanceId, float current)
    {
        if (!_baseValues.TryGetValue(instanceId, out float original))
        {
            original = current;
            _baseValues[instanceId] = original;
        }
        return original + ExtraTime;
    }

    /// <summary>Rezos cuyo objeto de efecto se apaga solo despues de un tiempo</summary>
    public static bool IsTimedEffectObject(string name)
    {
        return name.StartsWith("PR14_effects")   // Jabera al Veneno de los Celos
            || name.StartsWith("PR03_effects");  // Tañir del Retorcido
    }
}

// Jabera y Tañir: el efecto se apaga despues de 'delayTime' segundos
[HarmonyPatch(typeof(DisableObjectUsingCustomTimeline), nameof(DisableObjectUsingCustomTimeline.OnEnable))]
class DisableObject_OnEnable_Patch
{
    public static void Prefix(DisableObjectUsingCustomTimeline __instance)
    {
        if (!__instance.autoDisable || !PrayerDuration.IsTimedEffectObject(__instance.gameObject.name))
            return;

        __instance.delayTime = PrayerDuration.Adjust(__instance.GetInstanceID(), __instance.delayTime);
    }
}

// Carcelera del Dulce Socorro: el escudo se quita con un evento a los 10 s
[HarmonyPatch(typeof(TimedEventsOnEnable), nameof(TimedEventsOnEnable.OnEnable))]
class TimedEvents_OnEnable_Patch
{
    public static void Prefix(TimedEventsOnEnable __instance)
    {
        if (!__instance.gameObject.name.StartsWith("PR102_effects") || __instance.timedEvents == null)
            return;

        int index = 0;
        foreach (var timedEvent in __instance.timedEvents)
        {
            if (timedEvent != null)
            {
                int key = __instance.GetInstanceID() * 31 + index;
                timedEvent.OnEnableDelay = PrayerDuration.Adjust(key, timedEvent.OnEnableDelay);
            }
            index++;
        }
    }
}

// Tiento a tus Cabellos Espinados
[HarmonyPatch(typeof(PR16_Logic), nameof(PR16_Logic.OnEnable))]
class PR16_OnEnable_Patch
{
    public static void Prefix(PR16_Logic __instance)
    {
        __instance.activeTime = PrayerDuration.Adjust(__instance.GetInstanceID(), __instance.activeTime);
    }
}

// Alboreá al Despertar del Hierro
[HarmonyPatch(typeof(PR06_Logic), nameof(PR06_Logic.OnPrayerCharge))]
class PR06_OnPrayerCharge_Patch
{
    public static void Prefix(PR06_Logic __instance)
    {
        __instance.activeTime = PrayerDuration.Adjust(__instance.GetInstanceID(), __instance.activeTime);
    }
}

// Seguiriya al Recuerdo de tus Ojos
[HarmonyPatch(typeof(PR15_Logic), nameof(PR15_Logic.OnPrayerCharge))]
class PR15_OnPrayerCharge_Patch
{
    public static void Prefix(PR15_Logic __instance)
    {
        var request = __instance.bulletTimeNormal;
        if (request != null)
            request.bulletTimeDuration = PrayerDuration.Adjust(__instance.GetInstanceID(), request.bulletTimeDuration);
    }
}
