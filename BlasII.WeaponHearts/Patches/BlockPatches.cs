using BlasII.WeaponHearts.UI;
using HarmonyLib;
using Il2CppTGK.Game.Components.UI;
using UnityEngine;

namespace BlasII.WeaponHearts.Patches;

/// <summary>
/// Mientras la ventana de corazones esta abierta, la ventana de fondo
/// (inventario o menu del reclinatorio) no debe reaccionar
/// </summary>
internal static class Blocker
{
    public static bool MenuBlocking => Main.WeaponHearts?.Menu?.IsBlocking == true;

    public static bool InventoryBlocked => MenuBlocking && !Main.WeaponHearts.Menu.FromPrieDieu;

    public static bool PrieDieuBlocked => MenuBlocking && Main.WeaponHearts.Menu.FromPrieDieu;

    /// <summary>True si el objeto es parte de la ventana de fondo y la nuestra esta abierta</summary>
    public static bool IsBlockedObject(Component component)
    {
        if (!MenuBlocking || component == null)
            return false;

        return UIHelper.IsChildOf(component.transform, Main.WeaponHearts.Menu.BlockRoot);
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

// ---------- Menu del reclinatorio: moverse, aceptar y levantarse ----------

[HarmonyPatch(typeof(PrieuDieuMenuLogic), nameof(PrieuDieuMenuLogic.OnMoveUp))]
class PrieDieu_MoveUp_Patch
{
    public static bool Prefix() => !Blocker.PrieDieuBlocked;
}

[HarmonyPatch(typeof(PrieuDieuMenuLogic), nameof(PrieuDieuMenuLogic.OnMoveDown))]
class PrieDieu_MoveDown_Patch
{
    public static bool Prefix() => !Blocker.PrieDieuBlocked;
}

[HarmonyPatch(typeof(PrieuDieuMenuLogic), nameof(PrieuDieuMenuLogic.OnPressAccept))]
class PrieDieu_Accept_Patch
{
    public static bool Prefix() => !Blocker.PrieDieuBlocked;
}

[HarmonyPatch(typeof(PrieuDieuMenuLogic), nameof(PrieuDieuMenuLogic.OnPressCancel))]
class PrieDieu_Cancel_Patch
{
    public static bool Prefix() => !Blocker.PrieDieuBlocked;
}

// ---------- Navegacion (flechas) dentro de la ventana de fondo ----------

[HarmonyPatch(typeof(UINavigableGroup), nameof(UINavigableGroup.HandleCommand))]
class NavigableGroup_Command_Patch
{
    public static bool Prefix(UINavigableGroup __instance) => !Blocker.IsBlockedObject(__instance);
}

[HarmonyPatch(typeof(UINavigableControl), nameof(UINavigableControl.HandleCommand))]
class NavigableControl_Command_Patch
{
    public static bool Prefix(UINavigableControl __instance) => !Blocker.IsBlockedObject(__instance);
}

[HarmonyPatch(typeof(UINavigableListGroup), nameof(UINavigableListGroup.HandleCommand))]
class NavigableListGroup_Command_Patch
{
    public static bool Prefix(UINavigableListGroup __instance) => !Blocker.IsBlockedObject(__instance);
}
