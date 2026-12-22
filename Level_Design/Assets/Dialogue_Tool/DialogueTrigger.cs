using UnityEngine;

public class DialogueTrigger : MonoBehaviour
{
    [SerializeField] private DialogueAsset dialogue;
    [SerializeField] private bool playOnce = false;
    [SerializeField] private bool startOnEnter = false; // true = automatico, false = requiere tecla

    private bool playerInside;
    private bool alreadyPlayed;

    private void Update()
    {
        if (!startOnEnter && playerInside && Input.GetKeyDown(KeyCode.E))
            Play();
    }

    private void OnTriggerEnter2D(Collider2D other) => OnEnter(other.gameObject);
    private void OnTriggerExit2D(Collider2D other) => OnExit(other.gameObject);
    private void OnTriggerEnter(Collider other) => OnEnter(other.gameObject);
    private void OnTriggerExit(Collider other) => OnExit(other.gameObject);

    private void OnEnter(GameObject go)
    {
        if (!go.CompareTag("Player")) return;
        playerInside = true;
        if (startOnEnter) Play();
    }

    private void OnExit(GameObject go)
    {
        if (go.CompareTag("Player")) playerInside = false;
    }

    // Tambien puedes llamarlo desde un UnityEvent, un boton, etc.
    public void Play()
    {
        if (playOnce && alreadyPlayed) return;
        if (DialogueRunner.instance == null) return;

        alreadyPlayed = true;
        DialogueRunner.instance.StartDialogue(dialogue);
    }
}