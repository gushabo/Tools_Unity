using System;
using UnityEngine;
using TMPro;

public class LocalizedLabel : MonoBehaviour
{
    [SerializeField] private string key;
    private TMP_Text label;

    private void Awake()
    {
        label = GetComponent<TMP_Text>();
    }

    private void OnEnable()
    {
        LanguageManager.onLanguageChanged += Refresh;
        // Refresh();
    }
    
    private void OnDisable()
    {
        LanguageManager.onLanguageChanged -= Refresh;
    }

    private void Start()
    {
        Refresh();
    }

    private void Refresh()
    {
        label.text = LanguageManager.Translate(key);
    }
}