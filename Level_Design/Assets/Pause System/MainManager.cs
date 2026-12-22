using System;
using UnityEngine;

public class MainManager : MonoBehaviour
{
    // ----- SingleTon ---------
    #region Singleton
    public static MainManager Instance { get; private set; }
    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        //DontDestroyOnLoad(gameObject);
    }

    public static MainManager GetInstance() => Instance;

    private void OnDestroy()
    {
        if (Instance == this)
        {
            Instance = null;
        }
    }
    #endregion
    // ------ Fin del singleton  ---------

    public GameState gameState;
    public Action<GameState> OnChangeGameState;
    
    public bool canPause;
    
    private void Start()
    {
        gameState = GameState.Play;
        canPause = true;
    }
    public void PauseGame()
    {
        if (canPause)
        {
            if (gameState == GameState.Pause)
            {
                ChangeGameState(GameState.Play);
            }
            else if (gameState == GameState.Play)
            {
                ChangeGameState(GameState.Pause);
            }
        }
    }
    private void ChangeGameState(GameState newGameState)
    {
        if (!canPause) return;
        
        gameState = newGameState;
        OnChangeGameState?.Invoke(gameState);
    }
}
public enum GameState
{
    Play,
    Pause,
    GameOver
}