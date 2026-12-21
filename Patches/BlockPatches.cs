using BlasII.WeaponHearts.UI;
using HarmonyLib;
using Il2CppTGK.Game.Components.UI;
using UnityEngine;

namespace BlasII.WeaponHearts.Patches;

/// <summary>
/// Mientras la ventana de corazones esta abierta, el inventario de fondo no debe reaccionar
/// </summary>
internal static class Blocker
{
    public static bool InventoryBlocked => Main.WeaponHearts?.Menu?.IsBlocking == true;

    /// <summary>True si el objeto es parte del inventario y la ventana esta abierta</summary>
    public static bool IsBlockedInventoryObject(Component component)
    {
        if (!InventoryBlocked || component == null)
            return false;

        return UIHelper.IsChildOf(component.transform, Main.WeaponHearts.Menu.InventoryRoot);
    }
}

// ---------- Inventario: salir, cambiar pestaña, mapa ----------

[HarmonyPatch(typeof(InventoryWindowLogic), nameof(InventoryWindowLogic.OnExitPressed))]
class Inventory_Exit_Patch
{
    public static bool Prefix() => !Blocker.InventoryBlocked;
}

[HarmonyPatch(typeof(InventoryWindowLogic), nameof(InventoryWindowLogic.OnNextTabPressed))]
class Inventory_NextTab_Patch
{
    public static bool Prefix() => !Blocker.InventoryBlocked;
}

[HarmonyPatch(typeof(InventoryWindowLogic), nameof(InventoryWindowLogic.OnPreviousTabPressed))]
class Inventory_PreviousTab_Patch
{
    public static bool Prefix() => !Blocker.InventoryBlocked;
}

[HarmonyPatch(typeof(InventoryWindowLogic), nameof(InventoryWindowLogic.OnMapPressed))]
class Inventory_Map_Patch
{
    public static bool Prefix() => !Blocker.InventoryBlocked;
}

// ---------- Menu de armas: cambiar arma (Y/P) y comprar habilidades ----------

[HarmonyPatch(typeof(WeaponMemoriesWidget), nameof(WeaponMemoriesWidget.OnNextWeaponPressed))]
class Weapons_Next_Patch
{
    public static bool Prefix() => !Blocker.InventoryBlocked;
}

[HarmonyPatch(typeof(WeaponMemoriesWidget), nameof(WeaponMemoriesWidget.OnPreviousWeaponPressed))]
class Weapons_Previous_Patch
{
    public static bool Prefix() => !Blocker.InventoryBlocked;
}

[HarmonyPatch(typeof(WeaponMemoriesWidget), nameof(WeaponMemoriesWidget.OnUnlockPressed))]
class Weapons_Unlock_Patch
{
    public static bool Prefix() => !Blocker.InventoryBlocked;
}

// ---------- Navegacion (flechas) dentro del inventario ----------

[HarmonyPatch(typeof(UINavigableGroup), nameof(UINavigableGroup.HandleCommand))]
class NavigableGroup_Command_Patch
{
    public static bool Prefix(UINavigableGroup __instance) => !Blocker.IsBlockedInventoryObject(__instance);
}

[HarmonyPatch(typeof(UINavigableControl), nameof(UINavigableControl.HandleCommand))]
class NavigableControl_Command_Patch
{
    public static bool Prefix(UINavigableControl __instance) => !Blocker.IsBlockedInventoryObject(__instance);
}

[HarmonyPatch(typeof(UINavigableListGroup), nameof(UINavigableListGroup.HandleCommand))]
class NavigableListGroup_Command_Patch
{
    public static bool Prefix(UINavigableListGroup __instance) => !Blocker.IsBlockedInventoryObject(__instance);
}
