using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Pool;

// 로컬 전용 파티클/사운드 풀. 처음 사용할 때 자동 생성되어 씬 전환 후에도 유지
public class EffectPool : MonoBehaviour
{
    private static EffectPool instance;

    public static EffectPool Instance
    {
        get
        {
            if (instance == null)
            {
                var go = new GameObject(nameof(EffectPool));
                DontDestroyOnLoad(go);
                instance = go.AddComponent<EffectPool>();
            }
            return instance;
        }
    }

    private readonly Dictionary<ParticleSystem, ObjectPool<ParticleSystem>> particlePools = new();
    private ObjectPool<AudioSource> soundPool;

    private void Awake()
    {
        soundPool = new ObjectPool<AudioSource>(
            createFunc: () =>
            {
                var source = new GameObject("Sound").AddComponent<AudioSource>();
                source.transform.SetParent(transform);
                source.playOnAwake = false;
                return source;
            },
            actionOnGet: s => s.gameObject.SetActive(true),
            actionOnRelease: s => s.gameObject.SetActive(false),
            actionOnDestroy: s => Destroy(s.gameObject));
    }

    private void OnDestroy()
    {
        if (instance == this)
            instance = null;
    }

    public void PlayParticle(ParticleSystem prefab, Vector3 position, Quaternion rotation)
    {
        if (!particlePools.TryGetValue(prefab, out var pool))
            particlePools[prefab] = pool = CreateParticlePool(prefab);

        ParticleSystem particle = pool.Get();
        particle.transform.SetPositionAndRotation(position, rotation);
        particle.Play(true);
    }

    // 내 화면 가장자리에서 이 비율만큼 바깥까지는 화면 안으로 봄 (가장자리에 걸친 캐릭터의 소리가 끊기지 않게)
    private const float ScreenMargin = 0.05f;

    // 내 화면(메인 카메라)에 보이는 곳에서 난 소리만 재생. 화면 밖에서 난 소리는 들리지 않음
    public void PlaySound(AudioClip clip, Vector3 position)
    {
        if (!IsOnScreen(position)) return;

        AudioSource source = soundPool.Get();
        source.transform.position = position;
        source.clip = clip;
        source.volume = 1f;
        source.Play();
        StartCoroutine(ReleaseSoundAfter(source, clip.length));
    }

    // 화면 위치와 상관없이 항상 들리는 소리 (UI 클릭, 승리/패배, 시간 초과 등)
    public static void PlayUI(AudioClip clip, float volume = 1f)
    {
        if (clip == null || Application.isBatchMode) return; // 데디케이티드 서버는 연출 불필요

        EffectPool pool = Instance;
        AudioSource source = pool.soundPool.Get();
        source.clip = clip;
        source.volume = volume;
        source.Play();
        pool.StartCoroutine(pool.ReleaseSoundAfter(source, clip.length));
    }

    private static Camera cachedCamera;

    private static bool IsOnScreen(Vector3 position)
    {
        if (cachedCamera == null || !cachedCamera.isActiveAndEnabled) cachedCamera = Camera.main;
        if (cachedCamera == null) return true; // 카메라가 없으면 거르지 않음

        Vector3 viewport = cachedCamera.WorldToViewportPoint(position);
        return viewport.z >= 0f
               && viewport.x >= -ScreenMargin && viewport.x <= 1f + ScreenMargin
               && viewport.y >= -ScreenMargin && viewport.y <= 1f + ScreenMargin;
    }

    private System.Collections.IEnumerator ReleaseSoundAfter(AudioSource source, float delay)
    {
        yield return new WaitForSecondsRealtime(delay);
        soundPool.Release(source);
    }

    private ObjectPool<ParticleSystem> CreateParticlePool(ParticleSystem prefab)
    {
        ObjectPool<ParticleSystem> pool = null;
        pool = new ObjectPool<ParticleSystem>(
            createFunc: () =>
            {
                ParticleSystem particle = Instantiate(prefab, transform);
                var main = particle.main;
                main.stopAction = ParticleSystemStopAction.Callback; // 재생이 끝나면 PooledParticle이 풀로 반환
                particle.gameObject.AddComponent<PooledParticle>().Init(pool);
                return particle;
            },
            actionOnGet: p => p.gameObject.SetActive(true),
            actionOnRelease: p => p.gameObject.SetActive(false),
            actionOnDestroy: p => Destroy(p.gameObject));
        return pool;
    }

    private class PooledParticle : MonoBehaviour
    {
        private ObjectPool<ParticleSystem> pool;
        private ParticleSystem particle;

        public void Init(ObjectPool<ParticleSystem> owner)
        {
            pool = owner;
            particle = GetComponent<ParticleSystem>();
        }

        private void OnParticleSystemStopped() => pool.Release(particle);
    }
}
