using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Efectos de palabras (color, onda, temblor) para UN idioma.
/// Van separados por idioma porque las palabras a resaltar cambian
/// ("peligro" en espanol, "danger" en ingles, "danger" en frances...).
/// Usa los mismos structs que ya existen dentro de DialogueUI.
/// </summary>
[System.Serializable]
public class WordEffects
{
    public List<DialogueUI.ColoredWord> colored = new List<DialogueUI.ColoredWord>();
    public List<DialogueUI.WavyWord> wavy = new List<DialogueUI.WavyWord>();
    public List<DialogueUI.ShakyWord> shaky = new List<DialogueUI.ShakyWord>();
}

/// <summary>
/// Una linea de dialogo completa: nombre del personaje, texto y efectos,
/// todo en cada idioma. Se pasa directo a DialogueUI.ShowLocalizedDialogue().
/// </summary>
[System.Serializable]
public class LocalizedDialogueLine
{
    public LocalizedText speakerName;
    public LocalizedText dialogue;

    [Header("Efectos por idioma")]
    public WordEffects englishEffects;
    public WordEffects spanishEffects;
    public WordEffects frenchEffects;

    public WordEffects GetEffects(Language lang)
    {
        WordEffects fx = lang switch
        {
            Language.Spanish => spanishEffects,
            Language.French => frenchEffects,
            _ => englishEffects,
        };

        return fx ?? new WordEffects();
    }
}