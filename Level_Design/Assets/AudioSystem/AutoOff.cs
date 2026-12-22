using System;
using UnityEngine;

public class AutoOff : MonoBehaviour
{
    public float time;
    public float timeToDie = 3;
    private void OnEnable()
    {
        time = timeToDie;
    }

    public void SetTime(float _time)
    {
        timeToDie = _time;
        time = timeToDie;
    }

    private void Update()
    {
        time -= Time.deltaTime;
        if (time <= 0)
        {
            gameObject.SetActive(false);
        }
    }
}
