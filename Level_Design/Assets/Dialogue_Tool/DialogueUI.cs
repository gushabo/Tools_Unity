using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEngine;
using TMPro; // Usamos TextMeshPro para texto de mejor calidad

/// <summary>
/// Controla el cuadro de dialogo: nombre del personaje + texto que dice,
/// con efecto de escritura letra por letra (typewriter) usando FixedUpdate,
/// coloreado de palabras especificas, pausas en la puntuacion, animacion
/// de "rebote" al aparecer cada letra, movimiento tipo onda seno y
/// movimiento tipo temblor (shake) en palabras especificas.
///
/// Al usar un acumulador propio en vez de una Coroutine con WaitForSeconds,
/// el sistema puede pausarse llamando a SetPaused(true) SIN necesidad de
/// tocar Time.timeScale.
///
/// Colocar este script en el GameObject "DialoguePanel" del Canvas.
/// </summary>
public class DialogueUI : MonoBehaviour
{
    /// <summary>
    /// Representa una palabra del dialogo que debe pintarse de un color especifico.
    /// Aparece en el Inspector con el selector de color nativo de Unity.
    /// </summary>
    [System.Serializable]
    public struct ColoredWord
    {
        [Tooltip("Palabra exacta a colorear (no distingue mayusculas/minusculas)")]
        public string word;

        [Tooltip("Color que tendra esa palabra")]
        public Color color;
    }

    /// <summary>
    /// Representa una palabra del dialogo que debe moverse en forma de onda (seno).
    /// </summary>
    [System.Serializable]
    public struct WavyWord
    {
        [Tooltip("Palabra exacta a animar (no distingue mayusculas/minusculas)")]
        public string word;

        [Tooltip("Que tan alto sube y baja cada letra (en unidades de la UI)")]
        public float amplitude;

        [Tooltip("Que tan rapido oscila la onda")]
        public float frequency;
    }

    /// <summary>
    /// Representa una palabra del dialogo que debe temblar (shake).
    /// Cada letra se desplaza aleatoriamente: ox = rand(-range, range), oy = rand(-range, range).
    /// </summary>
    [System.Serializable]
    public struct ShakyWord
    {
        [Tooltip("Palabra exacta a animar (no distingue mayusculas/minusculas)")]
        public string word;

        [Tooltip("Rango maximo de desplazamiento aleatorio en X e Y. ox = rand(-range, range), oy = rand(-range, range)")]
        public float range;
    }

    /// <summary>Rango de caracteres (en indices visibles) que debe ondular.</summary>
    private struct WaveRange
    {
        public int startIndex;
        public int endIndex; // inclusive
        public float amplitude;
        public float frequency;
    }

    /// <summary>Rango de caracteres (en indices visibles) que debe temblar.</summary>
    private struct ShakeRange
    {
        public int startIndex;
        public int endIndex; // inclusive
        public float range;
    }

    [Header("Referencias UI")]
    [Tooltip("Texto donde se muestra el nombre del personaje")]
    [SerializeField] private TMP_Text nameText;

    [Tooltip("Texto donde se muestra el dialogo")]
    [SerializeField] private TMP_Text dialogueText;

    [Tooltip("Panel/objeto raiz que se activa o desactiva para mostrar/ocultar el cuadro")]
    [SerializeField] private GameObject panelRoot;

    [Header("Efecto de escritura")]
    [Tooltip("Segundos de espera entre cada letra")]
    [SerializeField] private float letterDelay = 0.03f;

    [Tooltip("Si esta activo, se puede saltar la animacion presionando la tecla de avance")]
    [SerializeField] private bool allowSkip = true;

    [Header("Pausas de puntuacion")]
    [Tooltip("Caracteres que al aparecer generan una pausa mas larga antes de la siguiente letra")]
    [SerializeField] private char[] pauseCharacters = { '.' };

    [Tooltip("Segundos de espera despues de mostrar uno de los pauseCharacters (en vez de letterDelay)")]
    [SerializeField] private float pauseDelay = 0.045f;

    [Header("Animacion de aparicion (rebote por letra)")]
    [Tooltip("Si esta activo, cada letra aparece animando su escala de 0 a 1 con un pequeno rebote")]
    [SerializeField] private bool useAppearAnimation = true;

    [Tooltip("Duracion de la animacion de rebote por letra, en segundos. scale = backOut(age / appearDuration)")]
    [SerializeField] private float appearDuration = 0.14f;

    [Header("Dialogo (editable desde el Inspector)")]
    [Tooltip("Nombre del personaje que se mostrara arriba del cuadro")]
    [SerializeField] private string inspectorSpeakerName = "Nombre del Personaje";

    [Tooltip("Texto del dialogo. Escribelo en texto plano, sin etiquetas")]
    [TextArea(3, 8)]
    [SerializeField] private string inspectorDialogue = "Escribe aqui el dialogo que quieras probar.";

    [Header("Prueba: palabras con color (solo para testear en Play Mode)")]
    [Tooltip("Cada palabra listada aqui aparecera pintada de su color")]
    [SerializeField] private List<ColoredWord> testColoredWords = new List<ColoredWord>
    {
        new ColoredWord { word = "prueba", color = Color.red }
    };

    [Header("Prueba: palabras con onda (solo para testear en Play Mode)")]
    [Tooltip("Cada palabra listada aqui se movera en forma de onda mientras el dialogo este visible")]
    [SerializeField] private List<WavyWord> testWavyWords = new List<WavyWord>
    {
        new WavyWord { word = "onda", amplitude = 4f, frequency = 6f }
    };

    [Header("Prueba: palabras con temblor (solo para testear en Play Mode)")]
    [Tooltip("Cada palabra listada aqui temblara mientras el dialogo este visible")]
    [SerializeField] private List<ShakyWord> testShakyWords = new List<ShakyWord>
    {
        new ShakyWord { word = "temblor", range = 1.3f }
    };

    // --- Estado interno del efecto de escritura ---
    private string currentFullText = "";      // Texto ya con las etiquetas <color> aplicadas
    private int currentVisibleChars = 0;      // Cuantos caracteres VISIBLES llevamos revelados
    private int totalVisibleChars = 0;        // Total de caracteres visibles (sin contar tags)
    private float typeTimer = 0f;
    private float nextCharDelay = 0.03f;      // delay a usar para la proxima letra (puede ser letterDelay o pauseDelay)
    private bool isTyping = false;
    private bool isPaused = false;

    // --- Estado interno de las animaciones por caracter ---
    private float dialogueClock = 0f;         // reloj propio del dialogo, tambien respeta isPaused
    private float[] charRevealTime;           // momento (dialogueClock) en que cada letra se revelo, -1 si aun no
    private TMP_MeshInfo[] cachedMeshInfo;    // posiciones originales de los vertices, sin animar
    private List<WaveRange> currentWaveRanges = new List<WaveRange>();   // que rangos de letras ondulan
    private List<ShakeRange> currentShakeRanges = new List<ShakeRange>(); // que rangos de letras tiemblan

    public bool IsTyping => isTyping;
    public bool IsPaused => isPaused;

    private void Awake()
    {
        // Empieza oculto hasta que se llame a ShowDialogue
        if (panelRoot != null)
            panelRoot.SetActive(false);

        // Nos aseguramos de que el texto pueda interpretar tags como <color>
        if (dialogueText != null)
            dialogueText.richText = true;
    }
    
    // --- Localizacion ---
    private LocalizedDialogueLine currentLine;

    private void Start()
    {
        LanguageManager.onLanguageChanged += OnLanguageChanged;
    }

    private void OnDestroy()
    {
        LanguageManager.onLanguageChanged -= OnLanguageChanged;
    }

    /// <summary>Muestra una linea localizada en el idioma actual.</summary>
    public void ShowLocalizedDialogue(LocalizedDialogueLine line)
    {
        currentLine = line;
        Language lang = LanguageManager.Current;
        WordEffects fx = line.GetEffects(lang);

        ShowDialogue(line.speakerName.Get(lang), line.dialogue.Get(lang),
            fx.colored, fx.wavy, fx.shaky);
    }

    private void OnLanguageChanged()
    {
        // Si hay una linea en pantalla, la rehacemos en el nuevo idioma
        if (currentLine == null || panelRoot == null || !panelRoot.activeSelf) return;

        ShowLocalizedDialogue(currentLine);
        SkipTyping(); // se muestra completa, sin reiniciar la escritura
    }

    /// <summary>
    /// Muestra el cuadro de dialogo y comienza a escribir el texto letra por letra.
    /// </summary>
    /// <param name="speakerName">Nombre del personaje que habla</param>
    /// <param name="dialogue">Texto del dialogo (sin tags, texto plano)</param>
    /// <param name="coloredWords">Lista opcional de palabras a colorear</param>
    /// <param name="wavyWords">Lista opcional de palabras a animar con onda</param>
    /// <param name="shakyWords">Lista opcional de palabras a animar con temblor</param>
    public void ShowDialogue(string speakerName, string dialogue, List<ColoredWord> coloredWords = null,
                              List<WavyWord> wavyWords = null, List<ShakyWord> shakyWords = null)
    {
        if (panelRoot != null)
            panelRoot.SetActive(true);

        if (nameText != null)
            nameText.text = speakerName;

        // Los rangos de onda/temblor se calculan ANTES de insertar las
        // etiquetas de color, usando el texto plano original: los tags de
        // color no le "quitan" ni "agregan" caracteres visibles, asi que
        // los indices calculados aqui siguen siendo validos despues.
        currentWaveRanges = FindWaveRanges(dialogue, wavyWords);
        currentShakeRanges = FindShakeRanges(dialogue, shakyWords);

        // Si nos pasaron palabras a colorear, insertamos las etiquetas <color> aqui
        string finalText = dialogue;
        if (coloredWords != null && coloredWords.Count > 0)
            finalText = ApplyWordColors(dialogue, coloredWords);

        currentFullText = finalText;
        currentVisibleChars = 0;
        typeTimer = 0f;
        nextCharDelay = letterDelay;
        isTyping = true;

        if (dialogueText == null) return;

        // 1) Ponemos el texto completo (con tags) y forzamos a que se muestre
        //    TODO temporalmente para poder capturar la posicion "final" real
        //    de cada letra (necesaria para las animaciones de vertices).
        dialogueText.text = currentFullText;
        dialogueText.maxVisibleCharacters = int.MaxValue;
        dialogueText.ForceMeshUpdate();

        totalVisibleChars = dialogueText.textInfo.characterCount;
        cachedMeshInfo = dialogueText.textInfo.CopyMeshInfoVertexData(); // copia "limpia" de los vertices originales

        charRevealTime = new float[totalVisibleChars];
        for (int i = 0; i < charRevealTime.Length; i++)
            charRevealTime[i] = -1f;

        // 2) Ahora si, lo ocultamos de nuevo para arrancar el efecto de escritura
        dialogueText.maxVisibleCharacters = 0;
        dialogueText.ForceMeshUpdate();
    }

    /// <summary>
    /// Envuelve cada palabra indicada en coloredWords con una etiqueta
    /// TextMeshPro &lt;color=#RRGGBBAA&gt;...&lt;/color&gt;.
    /// Usa limites de palabra (\b) para no colorear coincidencias parciales
    /// (por ejemplo que "sol" no coloree parte de "solo").
    /// </summary>
    private string ApplyWordColors(string text, List<ColoredWord> coloredWords)
    {
        foreach (ColoredWord entry in coloredWords)
        {
            if (string.IsNullOrEmpty(entry.word))
                continue;

            string hex = ColorUtility.ToHtmlStringRGBA(entry.color);
            string pattern = $@"\b{Regex.Escape(entry.word)}\b";
            string replacement = $"<color=#{hex}>{entry.word}</color>";

            text = Regex.Replace(text, pattern, replacement, RegexOptions.IgnoreCase);
        }

        return text;
    }

    /// <summary>
    /// Busca cada palabra indicada en wavyWords dentro del texto PLANO
    /// (sin tags) y guarda el rango de indices de caracteres visibles que
    /// le corresponde, junto con su amplitud y frecuencia.
    /// </summary>
    private List<WaveRange> FindWaveRanges(string plainText, List<WavyWord> wavyWords)
    {
        List<WaveRange> ranges = new List<WaveRange>();
        if (wavyWords == null || string.IsNullOrEmpty(plainText))
            return ranges;

        foreach (WavyWord entry in wavyWords)
        {
            if (string.IsNullOrEmpty(entry.word))
                continue;

            string pattern = $@"\b{Regex.Escape(entry.word)}\b";
            foreach (Match match in Regex.Matches(plainText, pattern, RegexOptions.IgnoreCase))
            {
                ranges.Add(new WaveRange
                {
                    startIndex = match.Index,
                    endIndex = match.Index + match.Length - 1,
                    amplitude = entry.amplitude,
                    frequency = entry.frequency
                });
            }
        }

        return ranges;
    }

    /// <summary>
    /// Igual que FindWaveRanges, pero para las palabras que deben temblar.
    /// </summary>
    private List<ShakeRange> FindShakeRanges(string plainText, List<ShakyWord> shakyWords)
    {
        List<ShakeRange> ranges = new List<ShakeRange>();
        if (shakyWords == null || string.IsNullOrEmpty(plainText))
            return ranges;

        foreach (ShakyWord entry in shakyWords)
        {
            if (string.IsNullOrEmpty(entry.word))
                continue;

            string pattern = $@"\b{Regex.Escape(entry.word)}\b";
            foreach (Match match in Regex.Matches(plainText, pattern, RegexOptions.IgnoreCase))
            {
                ranges.Add(new ShakeRange
                {
                    startIndex = match.Index,
                    endIndex = match.Index + match.Length - 1,
                    range = entry.range
                });
            }
        }

        return ranges;
    }

    /// <summary>
    /// Revisa si el caracter visible con indice charIndex cae dentro de
    /// algun rango de onda, y si es asi devuelve su amplitud y frecuencia.
    /// </summary>
    private bool TryGetWave(int charIndex, out float amplitude, out float frequency)
    {
        for (int i = 0; i < currentWaveRanges.Count; i++)
        {
            WaveRange range = currentWaveRanges[i];
            if (charIndex >= range.startIndex && charIndex <= range.endIndex)
            {
                amplitude = range.amplitude;
                frequency = range.frequency;
                return true;
            }
        }

        amplitude = 0f;
        frequency = 0f;
        return false;
    }

    /// <summary>
    /// Revisa si el caracter visible con indice charIndex cae dentro de
    /// algun rango de temblor, y si es asi devuelve su rango maximo (range).
    /// </summary>
    private bool TryGetShake(int charIndex, out float range)
    {
        for (int i = 0; i < currentShakeRanges.Count; i++)
        {
            ShakeRange shakeRange = currentShakeRanges[i];
            if (charIndex >= shakeRange.startIndex && charIndex <= shakeRange.endIndex)
            {
                range = shakeRange.range;
                return true;
            }
        }

        range = 0f;
        return false;
    }

    /// <summary>
    /// Aqui ocurre el avance del texto (que letra toca revelar). Se usa
    /// FixedUpdate en vez de una Coroutine para poder pausarlo manualmente
    /// con isPaused, sin depender de Time.timeScale.
    /// </summary>
    private void FixedUpdate()
    {
        if (!isTyping || isPaused)
            return;

        typeTimer += Time.fixedDeltaTime;

        // El while permite revelar mas de un caracter en el mismo frame fijo
        // si el delay actual es menor al fixedDeltaTime.
        while (typeTimer >= nextCharDelay && currentVisibleChars < totalVisibleChars)
        {
            typeTimer -= nextCharDelay;
            currentVisibleChars++;

            // maxVisibleCharacters solo cuenta caracteres VISIBLES, ignora las
            // etiquetas de rich text, asi que nunca corta un <color> a la mitad.
            dialogueText.maxVisibleCharacters = currentVisibleChars;

            // Guardamos el instante exacto en que esta letra aparecio, para
            // que la animacion de rebote sepa su "edad" (age) en cada frame.
            charRevealTime[currentVisibleChars - 1] = dialogueClock;

            // Si la letra que acabamos de mostrar es un caracter de pausa
            // (como el punto), la SIGUIENTE letra tarda mas en aparecer.
            char shownChar = dialogueText.textInfo.characterInfo[currentVisibleChars - 1].character;
            nextCharDelay = IsPauseCharacter(shownChar) ? pauseDelay : letterDelay;
        }

        if (currentVisibleChars >= totalVisibleChars)
        {
            isTyping = false;
        }
    }

    private bool IsPauseCharacter(char c)
    {
        for (int i = 0; i < pauseCharacters.Length; i++)
        {
            if (pauseCharacters[i] == c)
                return true;
        }
        return false;
    }

    /// <summary>
    /// Se ejecuta cada frame visual. Aqui avanzamos el reloj propio del
    /// dialogo (que respeta isPaused) y actualizamos las animaciones de
    /// vertices (rebote al aparecer + onda + temblor) de las letras.
    /// </summary>
    private void Update()
    {
        if (!isPaused)
            dialogueClock += Time.deltaTime;

        // Seguimos animando mientras se este escribiendo, mientras alguna
        // letra siga en su animacion de rebote, o mientras haya alguna
        // palabra con onda/temblor visible (esas no paran por si solas).
        bool dialogueVisible = panelRoot != null && panelRoot.activeSelf;
        bool needsAnimation = isTyping || AnyCharacterStillAnimating() ||
                               currentWaveRanges.Count > 0 || currentShakeRanges.Count > 0;

        if (dialogueVisible && !isPaused && needsAnimation)
        {
            AnimateRevealedCharacters();
        }

        // HandleTestInput();
    }

    /// <summary>
    /// Recorre las letras ya reveladas y les aplica tres animaciones,
    /// combinadas sobre los mismos 4 vertices de cada letra:
    ///
    /// 1) Rebote al aparecer: mientras su "edad" sea menor a appearDuration,
    ///    se escala usando scale = backOut(age / appearDuration).
    /// 2) Onda: si la letra pertenece a una palabra "wavy", se le suma un
    ///    desplazamiento vertical tipo seno: y += amplitude * sin(tiempo * frecuencia + fase)
    /// 3) Temblor: si la letra pertenece a una palabra "shaky", se le suma
    ///    un desplazamiento aleatorio: ox = rand(-range, range), oy = rand(-range, range)
    /// </summary>
    private void AnimateRevealedCharacters()
    {
        if (dialogueText == null || cachedMeshInfo == null)
            return;

        TMP_TextInfo textInfo = dialogueText.textInfo;
        bool anyVertexChanged = false;

        for (int i = 0; i < currentVisibleChars; i++)
        {
            bool stillAppearing = useAppearAnimation && charRevealTime[i] >= 0f &&
                                   (dialogueClock - charRevealTime[i]) < appearDuration;

            bool hasWave = TryGetWave(i, out float waveAmplitude, out float waveFrequency);
            bool hasShake = TryGetShake(i, out float shakeRange);

            if (!stillAppearing && !hasWave && !hasShake)
                continue; // esta letra ya esta asentada y no tiene animaciones continuas, no hace falta tocarla

            TMP_CharacterInfo charInfo = textInfo.characterInfo[i];
            if (!charInfo.isVisible)
                continue;

            int materialIndex = charInfo.materialReferenceIndex;
            int vertexIndex = charInfo.vertexIndex;

            Vector3[] sourceVertices = cachedMeshInfo[materialIndex].vertices;      // posiciones originales (sin animar)
            Vector3[] destinationVertices = textInfo.meshInfo[materialIndex].vertices; // las que realmente se dibujan

            // Centro del caracter (promedio de sus 4 esquinas)
            Vector3 center = (sourceVertices[vertexIndex + 0] + sourceVertices[vertexIndex + 1] +
                               sourceVertices[vertexIndex + 2] + sourceVertices[vertexIndex + 3]) / 4f;

            // --- 1) Escala de aparicion ---
            float scale = 1f;
            if (stillAppearing)
            {
                float t = Mathf.Clamp01((dialogueClock - charRevealTime[i]) / appearDuration);
                scale = BackOut(t);
            }

            // --- 2) Offset de onda (usamos el indice de la letra como fase,
            //         para que la onda "viaje" a lo largo de la palabra) ---
            float waveOffsetY = 0f;
            if (hasWave)
                waveOffsetY = waveAmplitude * Mathf.Sin(dialogueClock * waveFrequency + i * 0.4f);

            // --- 3) Offset de temblor: aleatorio en X e Y, recalculado cada frame ---
            Vector3 shakeOffset = Vector3.zero;
            if (hasShake)
            {
                float ox = Random.Range(-shakeRange, shakeRange);
                float oy = Random.Range(-shakeRange, shakeRange);
                shakeOffset = new Vector3(ox, oy, 0f);
            }

            Vector3 totalOffset = new Vector3(0f, waveOffsetY, 0f) + shakeOffset;

            for (int v = 0; v < 4; v++)
            {
                Vector3 originalOffset = sourceVertices[vertexIndex + v] - center;
                Vector3 scaledPosition = center + originalOffset * scale;
                destinationVertices[vertexIndex + v] = scaledPosition + totalOffset;
            }

            anyVertexChanged = true;
        }

        if (anyVertexChanged)
        {
            // Empuja los cambios de vertices a la malla real que se renderiza
            dialogueText.UpdateVertexData(TMP_VertexDataUpdateFlags.Vertices);
        }
    }

    /// <summary>
    /// Curva de easing "back out": empieza en 0, se pasa un poco de 1
    /// (efecto de rebote/overshoot) y se asienta exactamente en 1.
    /// </summary>
    private float BackOut(float t)
    {
        const float c1 = 1.70158f;
        const float c3 = c1 + 1f;
        t -= 1f;
        return 1f + c3 * t * t * t + c1 * t * t;
    }

    private bool AnyCharacterStillAnimating()
    {
        if (!useAppearAnimation || charRevealTime == null) return false;

        for (int i = 0; i < currentVisibleChars; i++)
        {
            if (charRevealTime[i] >= 0f && dialogueClock - charRevealTime[i] < appearDuration)
                return true;
        }
        return false;
    }

    /// <summary>
    /// Pausa o reanuda TODAS las animaciones (escritura, rebote, onda y
    /// temblor) sin tocar Time.timeScale.
    /// </summary>
    public void SetPaused(bool paused)
    {
        isPaused = paused;
    }

    /// <summary>
    /// Muestra el texto completo de inmediato, saltando la animacion de
    /// escritura y dejando todas las letras ya asentadas (sin rebote).
    /// La onda y el temblor, si hay, siguen funcionando con normalidad.
    /// </summary>
    public void SkipTyping()
    {
        if (!isTyping) return;

        currentVisibleChars = totalVisibleChars;
        dialogueText.maxVisibleCharacters = totalVisibleChars;

        // Marcamos todas las letras como "ya terminaron su animacion" para
        // que no aparezcan de golpe con rebote al hacer skip.
        for (int i = 0; i < charRevealTime.Length; i++)
            charRevealTime[i] = dialogueClock - appearDuration;

        isTyping = false;
    }

    /// <summary>
    /// Oculta el cuadro de dialogo.
    /// </summary>
    public void HideDialogue()
    {
        if (panelRoot != null)
            panelRoot.SetActive(false);

        currentLine = null;
        isTyping = false;
    }

    // --- Metodos de prueba, se pueden borrar despues ---
    private void HandleTestInput()
    {
        // Presiona ESPACIO para probar el sistema con el nombre y dialogo
        // que hayas escrito en el Inspector (inspectorSpeakerName / inspectorDialogue),
        // o para saltar la animacion si ya esta escribiendo
        if (Input.GetKeyDown(KeyCode.Space))
        {
            if (isTyping && allowSkip)
            {
                SkipTyping();
            }
            else
            {
                ShowDialogue(inspectorSpeakerName, inspectorDialogue, testColoredWords, testWavyWords, testShakyWords);
            }
        }

        // Presiona ESCAPE para ocultarlo
        if (Input.GetKeyDown(KeyCode.Escape))
        {
            HideDialogue();
        }

        // Presiona P para pausar/reanudar TODO el dialogo (sin tocar timeScale)
        if (Input.GetKeyDown(KeyCode.P))
        {
            SetPaused(!isPaused);
        }
    }
}