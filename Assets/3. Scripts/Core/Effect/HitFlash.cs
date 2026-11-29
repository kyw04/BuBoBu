using UnityEngine;

// 맞았을 때 대상 스프라이트들을 잠깐 하얗게 번쩍이게 함. 붙이고 Play()만 부르면 됨 (로컬 연출, 동기화 없음)
// 대상의 머티리얼(일렁임 셰이더, 팀 색 틴트)은 건드리지 않고, 대상마다 같은 모양의 흰 실루엣을 위에 겹쳐 그림
public class HitFlash : MonoBehaviour
{
    [SerializeField] private SpriteRenderer[] targets;      // 비워 두면 자식의 SpriteRenderer 전체
    [SerializeField] private Material flashMaterial;        // Custom/SpriteFlash 머티리얼
    [SerializeField] private float duration = 0.12f;       // 번쩍임이 사라지는 시간
    [SerializeField, Range(0f, 1f)] private float startAlpha = 0.9f;
    [SerializeField] private int sortingOrderOffset = 1;    // 대상 중 가장 위에 있는 것보다 이만큼 위에 그림

    private SpriteRenderer[] overlays;
    private float remaining;

    private void Awake()
    {
        if (targets == null || targets.Length == 0)
            targets = GetComponentsInChildren<SpriteRenderer>(true);
    }

    public void Play()
    {
        if (Application.isBatchMode || flashMaterial == null) return;

        CreateOverlays();
        remaining = duration; // 번쩍이는 중에 또 맞으면 처음부터 다시
        UpdateOverlays();
    }

    private void LateUpdate()
    {
        if (remaining <= 0f) return;

        remaining -= Time.deltaTime;
        if (remaining <= 0f)
            SetOverlaysActive(false);
        else
            UpdateOverlays();
    }

    private void OnDisable()
    {
        // 번쩍이는 도중에 꺼져도(사망 등) 다음에 켜질 때 흰색이 남아 있지 않게
        remaining = 0f;
        SetOverlaysActive(false);
    }

    // 대상마다 자식으로 실루엣을 하나씩 만들어 둠 (위치/회전/크기는 부모를 그대로 따라감)
    private void CreateOverlays()
    {
        if (overlays != null) return;

        int topOrder = int.MinValue;
        foreach (SpriteRenderer target in targets)
            if (target != null) topOrder = Mathf.Max(topOrder, target.sortingOrder);

        overlays = new SpriteRenderer[targets.Length];
        for (int i = 0; i < targets.Length; i++)
        {
            SpriteRenderer target = targets[i];
            if (target == null) continue;

            var go = new GameObject("Hit Flash");
            go.transform.SetParent(target.transform, false);
            var overlay = go.AddComponent<SpriteRenderer>();
            overlay.sharedMaterial = flashMaterial;
            overlay.sortingLayerID = target.sortingLayerID;
            overlay.sortingOrder = topOrder + sortingOrderOffset;
            go.SetActive(false);
            overlays[i] = overlay;
        }
    }

    private void UpdateOverlays()
    {
        float alpha = startAlpha * Mathf.Clamp01(remaining / duration);
        for (int i = 0; i < overlays.Length; i++)
        {
            SpriteRenderer overlay = overlays[i];
            SpriteRenderer target = targets[i];
            if (overlay == null || target == null) continue;

            bool visible = target.enabled && target.gameObject.activeInHierarchy && target.sprite != null;
            overlay.gameObject.SetActive(visible);
            if (!visible) continue;

            // 애니메이션으로 바뀌는 프레임/뒤집기를 매 프레임 따라감
            overlay.sprite = target.sprite;
            overlay.flipX = target.flipX;
            overlay.flipY = target.flipY;
            overlay.color = new Color(1f, 1f, 1f, alpha);
        }
    }

    private void SetOverlaysActive(bool active)
    {
        if (overlays == null) return;
        foreach (SpriteRenderer overlay in overlays)
            if (overlay != null) overlay.gameObject.SetActive(active);
    }
}
