using NUnit.Framework;
using System;
using System.Collections.Generic;
using UnityEngine;

public class AudioManager : MonoBehaviour
{
    // Start is called once before the first execution of Update after the MonoBehaviour is created

    private static AudioManager _instance;
    public static AudioManager GetInstance()
    {
        return _instance;
    }


    [SerializeField] AudioLibrary audioLibraryAsset;
    AudioSource audioSource;

    [SerializeField] GameObject audio3dPrefab;
    List<AudioSource> audios3D = new List<AudioSource>();


    private void Awake()
    {
        _instance = this;
        audioSource = GetComponent<AudioSource>();
    }


    public void SetSound(AudioClip _clip)
    {

        audioSource.PlayOneShot(_clip);

    }

    public void SetSound(AUDIO_TYPE _audioType)
    {
        SetSound(audioLibraryAsset.GetSoundByType(_audioType));

    }

    public void SetSound(AUDIO_TYPE _audioType, Vector3 _pos)
    {
        SetSound(audioLibraryAsset.GetSoundByType(_audioType), _pos);

    }

    public void SetSound(AudioClip _clip, Vector3 _pos)
    {

        AudioSource currentAudio = Get3DaudioSource();
        currentAudio.transform.position = _pos;
        currentAudio.clip = _clip;
        currentAudio.GetComponent<AutoOff>().SetTime(_clip.length);
        currentAudio.gameObject.SetActive(true);
    }

    private AudioSource Get3DaudioSource()
    {
        for (int i = 0; i < audios3D.Count; i++)
        {

            if (!audios3D[i].gameObject.activeInHierarchy)
            {

                return audios3D[i];
            }

        }

        AudioSource newAudio = Instantiate(audio3dPrefab).GetComponent<AudioSource>();
        audios3D.Add(newAudio);
        return newAudio;
    }
}