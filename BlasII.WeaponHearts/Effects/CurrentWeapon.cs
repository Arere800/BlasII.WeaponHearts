using BlasII.ModdingAPI;
using Il2CppTGK.Game;
using System.Reflection;

namespace BlasII.WeaponHearts.Effects;

/// <summary>
/// Arma que el jugador lleva en la mano (nombre interno: Censer, Rapier, Rosary Blade, Mea Culpa, Whip)
/// </summary>
internal static class CurrentWeapon
{
    private static MethodInfo _getCurrentWeapon;
    private static bool _searched;

    /// <summary>Nombre del arma actual, o null si no se puede saber (por ejemplo, en el menu principal)</summary>
    public static string Get()
    {
        try
        {
            var manager = CoreCache.EquipmentManager;
            if (manager == null)
                return null;

            if (!_searched)
            {
                _searched = true;
                _getCurrentWeapon = manager.GetType().GetMethod("GetCurrentWeapon", System.Type.EmptyTypes)
                    ?? manager.GetType().GetMethod("GetCurrentWeaponID", System.Type.EmptyTypes);
                if (_getCurrentWeapon == null)
                    ModLog.Error("No se encontro como leer el arma actual");
            }

            var weapon = _getCurrentWeapon?.Invoke(manager, null) as UnityEngine.Object;
            return weapon != null ? weapon.name : null;
        }
        catch
        {
            return null;
        }
    }
}
