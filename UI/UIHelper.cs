using Il2CppTMPro;
using UnityEngine;

namespace BlasII.WeaponHearts.UI;

/// <summary>
/// Utilidades para copiar y editar la interfaz del juego
/// </summary>
internal static class UIHelper
{
    /// <summary>Cambia todos los textos (TextMeshPro) dentro de un objeto</summary>
    public static void SetText(GameObject obj, string text)
    {
        if (obj == null)
            return;

        foreach (var component in obj.GetComponentsInChildren<Component>(true))
        {
            var tmp = component != null ? component.TryCast<TMP_Text>() : null;
            if (tmp == null)
                continue;

            // La sombra (textUnder) va sin etiquetas de color, como en los textos del juego
            tmp.text = tmp.name == "textUnder" ? StripTags(text) : text;
        }
    }

    /// <summary>Quita las etiquetas de texto enriquecido como &lt;color=...&gt;</summary>
    public static string StripTags(string text)
    {
        return string.IsNullOrEmpty(text) ? text : System.Text.RegularExpressions.Regex.Replace(text, "<[^>]*>", string.Empty);
    }

    /// <summary>
    /// Apaga el sistema de traduccion del juego (I2 Localize) dentro de un objeto,
    /// para que no reemplace los textos que ponemos nosotros
    /// </summary>
    public static void DisableLocalization(GameObject obj)
    {
        if (obj == null)
            return;

        foreach (var component in obj.GetComponentsInChildren<Component>(true))
        {
            if (component == null || component.GetIl2CppType().Name != "Localize")
                continue;

            var behaviour = component.TryCast<Behaviour>();
            if (behaviour != null)
                behaviour.enabled = false;
        }
    }

    /// <summary>
    /// Busca un componente en el objeto revisando uno por uno (GetComponent&lt;T&gt; falla con algunos tipos)
    /// </summary>
    public static T Get<T>(Component obj) where T : Il2CppInterop.Runtime.InteropTypes.Il2CppObjectBase
    {
        if (obj == null)
            return null;

        foreach (var component in obj.GetComponents<Component>())
        {
            var result = component != null ? component.TryCast<T>() : null;
            if (result != null)
                return result;
        }
        return null;
    }

    /// <summary>Devuelve true si el objeto esta dentro de 'root'</summary>
    public static bool IsChildOf(Transform transform, Transform root)
    {
        if (root == null)
            return false;

        while (transform != null)
        {
            if (transform == root)
                return true;
            transform = transform.parent;
        }
        return false;
    }
}
