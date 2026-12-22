using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Tabla de textos sueltos por clave (menus, botones, mensajes del sistema).
/// Crear desde: Assets > Create > Localization > Table
/// </summary>
[CreateAssetMenu(fileName = "LocalizationTable", menuName = "Localization/Table")]
public class LocalizationTable : ScriptableObject
{
    [System.Serializable]
    public struct Entry
    {
        public string key;
        public LocalizedText text;
    }

    [SerializeField] private List<Entry> entries = new List<Entry>();

    private Dictionary<string, LocalizedText> lookup;

    public string Get(string key, Language lang)
    {
        if (lookup == null) BuildLookup();

        if (lookup.TryGetValue(key, out LocalizedText text))
            return text.Get(lang);

        Debug.LogWarning($"[Localization] Clave no encontrada: '{key}'");
        return key;
    }

    private void BuildLookup()
    {
        lookup = new Dictionary<string, LocalizedText>();
        foreach (Entry e in entries)
        {
            if (!string.IsNullOrEmpty(e.key))
                lookup[e.key] = e.text;
        }
    }

    // Reconstruye el diccionario si editas la tabla en el Editor
    private void OnValidate() => lookup = null;
}