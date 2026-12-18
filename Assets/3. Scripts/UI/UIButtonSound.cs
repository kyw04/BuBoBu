using UnityEngine;
using UnityEngine.UI;

// 버튼을 누르면 클릭음을 재생. 버튼과 같은 오브젝트에 붙임
[RequireComponent(typeof(Button))]
public class UIButtonSound : MonoBehaviour
{
    [SerializeField] private AudioClip clickSound;
    [SerializeField, Range(0f, 1f)] private float volume = 1f;

    private void Awake()
    {
        GetComponent<Button>().onClick.AddListener(() => EffectPool.PlayUI(clickSound, volume));
    }
}
