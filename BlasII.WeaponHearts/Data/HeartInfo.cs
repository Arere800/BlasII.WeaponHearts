using BlasII.ModdingAPI;
using Newtonsoft.Json;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace BlasII.WeaponHearts.Data;

/// <summary>
/// Un objeto equipable para un arma (corazon, incienso, rosario, empuñadura o cadena).
/// Cada uno vive en su propia carpeta: Modding\data\Weapon Hearts\ARMA\ID\
/// </summary>
internal class HeartInfo
{
    /// <summary>Identificador unico = nombre de la carpeta (se guarda con la partida, no cambiarlo despues)</summary>
    [JsonIgnore] public string Id { get; set; } = string.Empty;

    /// <summary>Arma a la que pertenece = nombre de la carpeta del arma (Censer, Rapier, Rosary Blade, Mea Culpa, Whip)</summary>
    [JsonIgnore] public string Weapon { get; set; } = string.Empty;

    /// <summary>Carpeta del objeto, relativa a Modding\data\Weapon Hearts\ (por ejemplo "Mea Culpa/COR01")</summary>
    [JsonIgnore] public string Folder { get; set; } = string.Empty;

    // ---------- info.json ----------

    /// <summary>Velocidad de la animacion de la imagen grande (cuadros por segundo)</summary>
    public float Fps { get; set; } = 10;

    /// <summary>Ancho de cada cuadro en heart_sheet.png</summary>
    public int FrameWidth { get; set; } = 140;

    /// <summary>Alto de cada cuadro en heart_sheet.png</summary>
    public int FrameHeight { get; set; } = 110;

    /// <summary>Cuantos cuadros usar de la hoja (0 = todos). Sirve si la ultima fila no esta llena</summary>
    public int Frames { get; set; } = 0;

    // ---------- effect.json ----------

    [JsonIgnore] public List<HeartEffect> Effects { get; set; } = new();

    // ---------- localization.txt ----------

    /// <summary>idioma → (clave → texto)</summary>
    [JsonIgnore] public Dictionary<string, Dictionary<string, string>> Texts { get; set; } = new();

    /// <summary>
    /// Texto en el idioma del juego. Si no existe en ese idioma usa ingles, y si tampoco, cualquiera
    /// </summary>
    public string GetText(string key)
    {
        string lang = HeartDatabase.CurrentLanguage;
        if (Texts.TryGetValue(lang, out var texts) && texts.TryGetValue(key, out var text))
            return text;
        if (Texts.TryGetValue("en", out texts) && texts.TryGetValue(key, out text))
            return text;
        foreach (var other in Texts.Values)
        {
            if (other.TryGetValue(key, out text))
                return text;
        }
        return null;
    }

    public string DisplayName => GetText("name") ?? Id;
    public string DisplayDescription => GetText("desc") ?? string.Empty;
    /// <summary>Historia del objeto (linea "lore:" del localization.txt); null si no tiene</summary>
    public string DisplayLore => GetText("lore");
}

/// <summary>Un efecto de effect.json. Que campos usa depende de Type</summary>
internal class HeartEffect
{
    /// <summary>WeaponDamage, PrayerDamage, DamageTaken, FervourCost, PrayerDuration, DashMomentum, PactParry, PactDuration, PactDamageTaken, MotionInputs, RootsWave o Stat</summary>
    public string Type { get; set; } = string.Empty;

    /// <summary>Para WeaponDamage: arma afectada (vacio = la del objeto, "All" = todas)</summary>
    public string Weapon { get; set; } = string.Empty;

    /// <summary>Porcentaje (+30 = 30% mas, -50 = la mitad)</summary>
    public float Percent { get; set; }

    /// <summary>Para PrayerDuration: segundos extra</summary>
    public float Seconds { get; set; }

    /// <summary>Para Stat: nombre interno de la estadistica del juego</summary>
    public string Stat { get; set; } = string.Empty;

    /// <summary>Para Stat: cantidad fija que se suma (ademas de Percent)</summary>
    public float Value { get; set; }
}

internal class EffectFile
{
    public List<HeartEffect> Effects { get; set; } = new();
}

/// <summary>
/// Lee los objetos de las carpetas de Modding\data\Weapon Hearts\:
///   ARMA\ID\info.json, effect.json, localization.txt e imagenes
/// </summary>
internal static class HeartDatabase
{
    /// <summary>Nombres internos de las armas del juego, en el orden del inventario</summary>
    public static readonly string[] WEAPONS = { "Censer", "Rapier", "Rosary Blade", "Mea Culpa", "Whip" };

    private static Dictionary<string, List<HeartInfo>> _byWeapon = new();
    private static Dictionary<string, HeartInfo> _byId = new();
    private static bool _loaded;

    public static string RootFolder => Path.Combine(Main.WeaponHearts.FileHandler.ModdingFolder, "data", Main.WeaponHearts.Name);

    public static List<HeartInfo> GetItems(string weaponId)
    {
        EnsureLoaded();
        return weaponId != null && _byWeapon.TryGetValue(weaponId, out var list) ? list : new List<HeartInfo>();
    }

    public static HeartInfo Find(string id)
    {
        EnsureLoaded();
        return id != null && _byId.TryGetValue(id, out var info) ? info : null;
    }

    public static void EnsureLoaded()
    {
        if (!_loaded)
            Load();
    }

    /// <summary>Codigo del idioma del juego (en, es, fr...)</summary>
    public static string CurrentLanguage
    {
        get
        {
            try
            {
                string code = Il2CppI2.Loc.LocalizationManager.CurrentLanguageCode;
                return string.IsNullOrEmpty(code) ? "en" : code;
            }
            catch
            {
                return "en";
            }
        }
    }

    /// <summary>Vuelve a leer todas las carpetas</summary>
    public static void Load()
    {
        _loaded = true;
        _byWeapon = new Dictionary<string, List<HeartInfo>>();
        _byId = new Dictionary<string, HeartInfo>();

        string root = RootFolder;
        try
        {
            // Crea las carpetas de las armas para que se vea donde va cada cosa
            foreach (string weapon in WEAPONS)
                Directory.CreateDirectory(Path.Combine(root, weapon));

            foreach (string weaponDir in Directory.GetDirectories(root))
            {
                string weapon = Path.GetFileName(weaponDir);
                if (weapon.StartsWith("_"))
                    continue;

                var list = new List<HeartInfo>();
                foreach (string heartDir in Directory.GetDirectories(weaponDir).OrderBy(d => d, System.StringComparer.OrdinalIgnoreCase))
                {
                    string id = Path.GetFileName(heartDir);
                    if (id.StartsWith("_"))
                        continue;

                    if (_byId.TryGetValue(id, out var repeated))
                    {
                        ModLog.Error($"El id {id} esta repetido ({repeated.Weapon} y {weapon}). Se ignora el de {weapon}");
                        continue;
                    }

                    var info = LoadHeart(heartDir, weapon, id);
                    list.Add(info);
                    _byId[id] = info;
                }
                _byWeapon[weapon] = list;
            }

            ModLog.Info($"Objetos cargados: {_byId.Count}");
        }
        catch (System.Exception e)
        {
            ModLog.Error($"Error leyendo las carpetas de {root}: {e.Message}");
        }
    }

    private static HeartInfo LoadHeart(string dir, string weapon, string id)
    {
        var info = new HeartInfo { Id = id, Weapon = weapon, Folder = $"{weapon}/{id}" };

        string infoPath = Path.Combine(dir, "info.json");
        if (File.Exists(infoPath))
        {
            try { JsonConvert.PopulateObject(File.ReadAllText(infoPath), info); }
            catch (System.Exception e) { ModLog.Error($"Error leyendo {weapon}/{id}/info.json: {e.Message}"); }
        }

        string effectPath = Path.Combine(dir, "effect.json");
        if (File.Exists(effectPath))
        {
            try { info.Effects = JsonConvert.DeserializeObject<EffectFile>(File.ReadAllText(effectPath))?.Effects ?? new(); }
            catch (System.Exception e) { ModLog.Error($"Error leyendo {weapon}/{id}/effect.json: {e.Message}"); }
        }

        string locPath = Path.Combine(dir, "localization.txt");
        if (File.Exists(locPath))
        {
            try { info.Texts = ParseLocalization(File.ReadAllLines(locPath)); }
            catch (System.Exception e) { ModLog.Error($"Error leyendo {weapon}/{id}/localization.txt: {e.Message}"); }
        }

        return info;
    }

    /// <summary>
    /// Mismo formato que los archivos de localizacion de la Modding API:
    ///   lang: en
    ///   name: Heart of Oils
    ///   desc: Texto.\nSegunda linea
    /// Las lineas que empiezan con # se ignoran
    /// </summary>
    private static Dictionary<string, Dictionary<string, string>> ParseLocalization(string[] lines)
    {
        var result = new Dictionary<string, Dictionary<string, string>>();
        Dictionary<string, string> current = null;

        foreach (string raw in lines)
        {
            string line = raw.Trim();
            if (line.Length == 0 || line.StartsWith("#"))
                continue;

            int colon = line.IndexOf(':');
            if (colon <= 0)
                continue;

            string key = line.Substring(0, colon).Trim();
            string value = line.Substring(colon + 1).Trim().Replace("\\n", "\n");

            if (key.Equals("lang", System.StringComparison.OrdinalIgnoreCase))
            {
                if (!result.TryGetValue(value, out current))
                {
                    current = new Dictionary<string, string>();
                    result[value] = current;
                }
            }
            else if (current != null)
            {
                current[key] = value;
            }
        }
        return result;
    }
}
