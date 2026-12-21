namespace BlasII.WeaponHearts.UI;

/// <summary>
/// Nombre del boton y de la ventana segun el arma seleccionada en el menu de armas
/// </summary>
internal static class WeaponNames
{
    public static string GetMenuName(string weaponId) => weaponId switch
    {
        "Censer" => "INCIENSOS",
        "Rapier" => "EMPUÑADURAS",
        "Rosary Blade" => "ROSARIOS",
        "Mea Culpa" => "CORAZONES",
        "Whip" => "CADENAS",
        _ => weaponId?.ToUpper() ?? string.Empty,
    };
}
