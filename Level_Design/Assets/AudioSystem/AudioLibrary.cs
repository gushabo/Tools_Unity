using System;
using UnityEngine;

[CreateAssetMenu(fileName = "AudioLibrary", menuName = "Scriptable Objects/AudioLibrary")]
public class AudioLibrary : ScriptableObject
{
    [SerializeField] AudioClipLibrary[] libraries;

    public AudioClip GetSoundByType(AUDIO_TYPE audioType)
    {
        for (int i = 0; i < libraries.Length; i++)
        {
            if (libraries[i].audioType == audioType)
            {
                return libraries[i].GetRandomAudio();
            }
        }

        Debug.LogError("No sound was found");
        return null;
    }
}

[Serializable]
public class AudioClipLibrary
{
    public AUDIO_TYPE audioType;
    [SerializeField] AudioClip[] clips;

    public AudioClip GetRandomAudio()
    {
        int audioIndez = UnityEngine.Random.Range(0, clips.Length);
        return clips[audioIndez];
    }
}

public enum AUDIO_TYPE
{
    FOOTSTEP,
    HEAL,
    SHADOW_MAGIC
}