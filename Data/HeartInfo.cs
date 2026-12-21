using BlasII.ModdingAPI;
using Newtonsoft.Json;
using System.Collections.Generic;
using System.IO;

namespace BlasII.WeaponHearts.Data;

/// <summary>
/// Un objeto equipable para un arma (corazon, incienso, rosario, empuñadura o cadena)
/// </summary>
internal class HeartInfo
{
    /// <summary>Identificador unico (no cambiarlo despues de usarlo, se guardara con la partida)</summary>
    public string Id { get; set; } = string.Empty;

    /// <summary>Nombre que se ve en la lista</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Texto de la derecha. Se puede usar \n para saltos de linea y &lt;color=#e91a23&gt;texto&lt;/color&gt;</summary>
    public string Description { get; set; } = string.Empty;

    /// <summary>Velocidad de la animacion de la imagen grande (cuadros por segundo)</summary>
    public float Fps { get; set; } = 10;

    /// <summary>Ancho de cada cuadro en la hoja de sprites (ID_sheet.png)</summary>
    public int FrameWidth { get; set; } = 140;

    /// <summary>Alto de cada cuadro en la hoja de sprites (ID_sheet.png)</summary>
    public int FrameHeight { get; set; } = 110;

    /// <summary>Cuantos cuadros usar de la hoja (0 = todos). Sirve si la ultima fila no esta llena</summary>
    public int Frames { get; set; } = 0;
}

/// <summary>
/// Lista de objetos por arma, leida de Modding\data\Weapon Hearts\hearts.json
/// </summary>
internal static class HeartDatabase
{
    public const string FILE_NAME = "hearts.json";

    private static Dictionary<string, List<HeartInfo>> _items = new();

    /// <summary>Nombre de cada arma en el archivo json</summary>
    private static string FileKey(string weaponId) => weaponId switch
    {
        "Censer" => "Veredicto",
        "Rapier" => "Sarmiento y Centella",
        "Rosary Blade" => "Ruego al Alba",
        "Mea Culpa" => "Mea Culpa",
        "Whip" => "Embrujo",
        _ => weaponId ?? string.Empty,
    };

    public static List<HeartInfo> GetItems(string weaponId)
    {
        return _items.TryGetValue(FileKey(weaponId), out var list) && list != null ? list : new List<HeartInfo>();
    }

    /// <summary>Lee el archivo. Si no existe, crea uno de ejemplo</summary>
    public static void Load(BlasIIMod mod)
    {
        string path = Path.Combine(mod.FileHandler.ModdingFolder, "data", mod.Name, FILE_NAME);

        try
        {
            if (!File.Exists(path))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllText(path, JsonConvert.SerializeObject(CreateExample(), Formatting.Indented));
                ModLog.Info($"Creado archivo de ejemplo: {path}");
            }

            _items = JsonConvert.DeserializeObject<Dictionary<string, List<HeartInfo>>>(File.ReadAllText(path))
                ?? new Dictionary<string, List<HeartInfo>>();
        }
        catch (System.Exception e)
        {
            ModLog.Error($"Error leyendo {FILE_NAME}: {e.Message}");
        }
    }

    private static Dictionary<string, List<HeartInfo>> CreateExample() => new()
    {
        { "Veredicto", Example("INC", "Incienso", 5) },
        { "Sarmiento y Centella", Example("EMP", "Empuñadura", 4) },
        { "Ruego al Alba", Example("ROS", "Rosario", 6) },
        { "Mea Culpa", Example("COR", "Corazón", 8) },
        { "Embrujo", Example("CAD", "Cadena", 3) },
    };

    private static List<HeartInfo> Example(string prefix, string name, int count)
    {
        var list = new List<HeartInfo>();
        for (int i = 1; i <= count; i++)
        {
            list.Add(new HeartInfo
            {
                Id = $"{prefix}{i:00}",
                Name = $"{name} de prueba {i}",
                Description = $"Descripción de prueba del {name.ToLower()} número {i}.\nAquí irá su efecto.",
            });
        }
        return list;
    }
}
