using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Conversacion completa (varias lineas) como asset reutilizable.
/// Crear desde: Assets > Create > Localization > Dialogue Asset
/// </summary>
[CreateAssetMenu(fileName = "NewDialogue", menuName = "Localization/Dialogue Asset")]
public class DialogueAsset : ScriptableObject
{
    public List<LocalizedDialogueLine> lines = new List<LocalizedDialogueLine>();
}