using UnityEngine;

// 배경음악. 씬에 두면 씬이 바뀌어도 이어서 재생됨
// 다음 씬에도 BgmPlayer가 있으면: 같은 곡이면 그 오브젝트는 지우고 이어서 재생, 다른 곡이면 곡을 바꿈
public class BgmPlayer : MonoBehaviour
{
    [SerializeField] private AudioClip clip;
    [SerializeField, Range(0f, 1f)] private float volume = 0.5f;

    private static BgmPlayer current;
    private AudioSource source;

    private void Awake()
    {
        if (Application.isBatchMode) // 데디케이티드 서버는 소리 불필요
        {
            Destroy(gameObject);
            return;
        }

        if (current != null && current != this)
        {
            current.Play(clip, volume);
            Destroy(gameObject);
            return;
        }

        current = this;
        transform.SetParent(null);
        DontDestroyOnLoad(gameObject);
        source = gameObject.AddComponent<AudioSource>();
        source.loop = true;
        source.playOnAwake = false;
        Play(clip, volume);
    }

    private void OnDestroy()
    {
        if (current == this)
            current = null;
    }

    private void Play(AudioClip newClip, float newVolume)
    {
        source.volume = newVolume;
        if (source.clip == newClip && source.isPlaying) return;

        source.clip = newClip;
        if (newClip != null) source.Play();
        else source.Stop();
    }
}
