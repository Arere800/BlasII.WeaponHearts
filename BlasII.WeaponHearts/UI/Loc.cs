using BlasII.ModdingAPI;
using System.Collections.Generic;
using System.Reflection;

namespace BlasII.WeaponHearts.UI;

/// <summary>
/// Textos traducidos con el sistema de la Modding API
/// (Modding\localization\Weapon Hearts.txt, sigue el idioma elegido en el juego)
/// </summary>
internal static class Loc
{
    private static FieldInfo _textsField;

    /// <summary>Texto traducido, o 'fallback' si la clave no existe en ningun idioma</summary>
    public static string Get(string key, string fallback)
    {
        return HasKey(key) ? Main.WeaponHearts.LocalizationHandler.Localize(key) : fallback;
    }

    /// <summary>
    /// La API escribe un error en el log si falta una clave, asi que primero se revisa si existe
    /// (por ejemplo, los objetos de prueba no tienen traduccion y usan el texto de hearts.json)
    /// </summary>
    private static bool HasKey(string key)
    {
        var handler = Main.WeaponHearts.LocalizationHandler;
        _textsField ??= handler.GetType().GetField("_textByLanguage", BindingFlags.NonPublic | BindingFlags.Instance);

        if (_textsField?.GetValue(handler) is not Dictionary<string, Dictionary<string, string>> languages)
            return true;

        foreach (var texts in languages.Values)
        {
            if (texts.ContainsKey(key))
                return true;
        }
        return false;
    }
}
