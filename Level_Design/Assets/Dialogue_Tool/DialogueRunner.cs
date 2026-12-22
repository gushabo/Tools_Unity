using System;
using UnityEngine;

public class DialogueRunner : MonoBehaviour
{
    public static DialogueRunner instance;

    [SerializeField] private DialogueUI dialogueUI;
    [SerializeField] private KeyCode advanceKey = KeyCode.E;
    [SerializeField] private KeyCode pauseKey = KeyCode.P;

    public static event Action onDialogueStarted;
    public static event Action onDialogueEnded;
    public static event Action<bool> onDialoguePaused; // true = pausado

    private DialogueAsset current;
    private int index;
    private bool isRunning;

    public bool IsRunning => isRunning;
    public bool IsPaused => dialogueUI != null && dialogueUI.IsPaused;

    private void Awake()
    {
        instance = this;
    }

    public void StartDialogue(DialogueAsset asset)
    {
        if (isRunning || asset == null || asset.lines.Count == 0) return;

        current = asset;
        index = 0;
        isRunning = true;

        onDialogueStarted?.Invoke();
        ShowCurrentLine();
    }

    private void Update()
    {
        if (!isRunning) return;

        // La pausa se puede alternar en cualquier momento
        if (Input.GetKeyDown(pauseKey))
        {
            TogglePause();
            return;
        }

        // En pausa no se avanza ni se salta la animacion
        if (IsPaused) return;

        if (!Input.GetKeyDown(advanceKey)) return;

        // Primer toque: completa la linea. Segundo: pasa a la siguiente.
        if (dialogueUI.IsTyping)
        {
            dialogueUI.SkipTyping();
            return;
        }

        index++;
        if (index < current.lines.Count)
            ShowCurrentLine();
        else
            EndDialogue();
    }

    // --- Pausa ---

    public void SetPaused(bool paused)
    {
        if (!isRunning || dialogueUI == null) return;
        if (dialogueUI.IsPaused == paused) return;

        dialogueUI.SetPaused(paused);
        onDialoguePaused?.Invoke(paused);
    }

    public void TogglePause()
    {
        SetPaused(!IsPaused);
    }

    // --- Flujo interno ---

    private void ShowCurrentLine()
    {
        dialogueUI.ShowLocalizedDialogue(current.lines[index]);
    }

    private void EndDialogue()
    {
        // Limpiamos la pausa para que el siguiente dialogo no arranque congelado
        if (dialogueUI.IsPaused)
        {
            dialogueUI.SetPaused(false);
            onDialoguePaused?.Invoke(false);
        }

        dialogueUI.HideDialogue();
        isRunning = false;
        current = null;
        onDialogueEnded?.Invoke();
    }
}