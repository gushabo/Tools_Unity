using UnityEngine;

public class P2 : MonoBehaviour
{

    void Update()
    {
        if (Input.GetKeyDown(KeyCode.Space))
        {
            AudioManager.GetInstance().SetSound(AUDIO_TYPE.FOOTSTEP, transform.position);
        }
        else if (Input.GetKeyUp(KeyCode.Q))
        {
            AudioManager.GetInstance().SetSound(AUDIO_TYPE.FOOTSTEP);
        }
        else if (Input.GetKeyUp(KeyCode.W))
        {
            AudioManager.GetInstance().SetSound(AUDIO_TYPE.SHADOW_MAGIC);
        }
        else if (Input.GetKeyUp(KeyCode.E))
        {
            AudioManager.GetInstance().SetSound(AUDIO_TYPE.FOOTSTEP);
        }
    }
}