using System;
using UnityEngine;

/// <summary>
/// Administra el idioma actual del juego. Es un singleton persistente
/// que guarda la eleccion del jugador y avisa a los demas sistemas
/// (como DialogueUI) cuando el idioma cambia.
/// </summary>
public class LanguageManager : MonoBehaviour
{
    public static LanguageManager instance;

    /// <summary>Se dispara cada vez que cambia el idioma.</summary>
    public static event Action onLanguageChanged;

    private const string PlayerPrefsKey = "game_language";

    [Header("Configuracion")]
    [SerializeField] private Language language = Language.Spanish;

    [Tooltip("Tabla con textos sueltos (menus, botones, etc.). Opcional si solo usas dialogos.")]
    [SerializeField] private LocalizationTable table;

    /// <summary>Idioma actual de esta instancia.</summary>
    public Language CurrentLanguage => language;

    /// <summary>
    /// Acceso estatico seguro: si aun no existe el manager devuelve English
    /// en vez de lanzar un NullReferenceException.
    /// </summary>
    public static Language Current => instance != null ? instance.language : Language.English;

    private void Awake()
    {
        if (instance != null && instance != this)
        {
            Destroy(gameObject);
            return;
        }

        instance = this;
        DontDestroyOnLoad(gameObject);

        // Si el jugador ya eligio idioma en otra sesion, lo recuperamos
        if (PlayerPrefs.HasKey(PlayerPrefsKey))
            language = (Language)PlayerPrefs.GetInt(PlayerPrefsKey);
    }

    /// <summary>Cambia el idioma, lo guarda y avisa a todos los suscritos.</summary>
    public void SetLanguage(Language newLanguage)
    {
        if (language == newLanguage) return;

        language = newLanguage;
        PlayerPrefs.SetInt(PlayerPrefsKey, (int)language);
        PlayerPrefs.Save();

        onLanguageChanged?.Invoke();
    }

    /// <summary>Cambia al siguiente idioma (+1). Despues del ultimo vuelve al primero.</summary>
    public void NextLanguage()
    {
        ChangeLanguageByOffset(+1);
    }

    /// <summary>Cambia al idioma anterior (-1). Antes del primero salta al ultimo.</summary>
    public void PreviousLanguage()
    {
        ChangeLanguageByOffset(-1);
    }

    /// <summary>Mueve el idioma actual 'offset' posiciones dentro del enum, de forma circular.</summary>
    public void ChangeLanguageByOffset(int offset)
    {
        int count = Enum.GetValues(typeof(Language)).Length;
        int newIndex = ((int)language + offset) % count;
        if (newIndex < 0) newIndex += count; // modulo negativo en C# puede dar valores negativos

        SetLanguage((Language)newIndex);
    }

    /// <summary>Version con int, para conectar a un Dropdown/Button de la UI desde el Inspector.</summary>
    public void SetLanguageByIndex(int index)
    {
        SetLanguage((Language)index);
    }

    /// <summary>Obtiene un texto suelto de la tabla segun el idioma actual.</summary>
    public string GetText(string key)
    {
        return table != null ? table.Get(key, language) : key;
    }

    /// <summary>Atajo estatico: LanguageManager.Translate("menu_play").</summary>
    public static string Translate(string key)
    {
        return instance != null ? instance.GetText(key) : key;
    }

#if UNITY_EDITOR
    // Permite cambiar el idioma desde el Inspector en Play Mode y ver el efecto al instante
    private void OnValidate()
    {
        if (Application.isPlaying && instance == this)
            onLanguageChanged?.Invoke();
    }
#endif
}

public enum Language
{
    English,
    Spanish,
    French,
}