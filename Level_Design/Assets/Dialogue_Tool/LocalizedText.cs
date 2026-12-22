using UnityEngine;

/// <summary>
/// Un texto con una version por idioma. Se puede usar como campo en
/// cualquier script o ScriptableObject y se edita comodo en el Inspector.
/// Si falta la traduccion pedida, cae a English.
/// </summary>
[System.Serializable]
public class LocalizedText
{
    [TextArea(4, 15)] public string english;
    [TextArea(4, 15)] public string spanish;
    [TextArea(4, 15)] public string french;

    public string Get(Language lang)
    {
        string result = lang switch
        {
            Language.Spanish => spanish,
            Language.French => french,
            _ => english,
        };

        return string.IsNullOrEmpty(result) ? english : result;
    }

    /// <summary>Texto en el idioma actual del LanguageManager.</summary>
    public string Current => Get(LanguageManager.Current);
}