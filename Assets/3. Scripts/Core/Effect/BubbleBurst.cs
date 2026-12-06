using System;
using System.Collections.Generic;
using DG.Tweening;
using TMPro;
using UnityEngine;

// 작은 거품들이 사방으로 튀어 나갔다가 '팡' 터지는 연출 (로컬 연출, 동기화 없음)
// 거품 터짐 스프라이트 시트(0번 = 온전한 거품, 이후 = 터지는 프레임)를 그대로 씀. 팀 색 등으로 틴트
[Serializable]
public class BubbleBurst
{
    [SerializeField] private Sprite[] frames;            // 0번: 온전한 거품, 1번~: 터지는 프레임
    [SerializeField] private int count = 10;
    [SerializeField] private float radius = 1.6f;          // 튀어 나가는 거리 (월드 단위, 개수마다 조금씩 다름)
    [SerializeField] private Vector2 size = new(0.35f, 0.7f); // 거품 크기 범위 (월드 단위)
    [SerializeField] private float flyTime = 0.35f;        // 튀어 나가는 시간
    [SerializeField] private float popFrameTime = 0.04f;   // 터지는 프레임 한 장 시간
    [SerializeField] private int sortingOrder = 22;

    private static readonly Stack<SpriteRenderer> pool = new();
    private static Transform poolRoot;

    public void Play(Vector3 position, Color color, float scale = 1f)
    {
        if (Application.isBatchMode || frames == null || frames.Length == 0 || count <= 0) return;

        for (int i = 0; i < count; i++)
        {
            SpriteRenderer sr = Get();
            sr.sprite = frames[0];
            sr.color = color;
            sr.sortingOrder = sortingOrder;

            // 고르게 퍼지되 조금씩 흔들어서 기계적으로 보이지 않게
            float angle = (i + UnityEngine.Random.Range(-0.35f, 0.35f)) / count * Mathf.PI * 2f;
            float distance = radius * scale * UnityEngine.Random.Range(0.55f, 1f);
            Vector3 target = position + new Vector3(Mathf.Cos(angle), Mathf.Sin(angle) * 0.8f + 0.15f, 0f) * distance;
            float bubbleSize = UnityEngine.Random.Range(size.x, size.y) * scale;
            float delay = UnityEngine.Random.Range(0f, 0.08f);

            Transform t = sr.transform;
            t.position = position;
            t.localScale = Vector3.one * (bubbleSize * 0.3f);

            Sequence seq = DOTween.Sequence().SetLink(sr.gameObject)
                .AppendInterval(delay)
                .Append(t.DOMove(target, flyTime).SetEase(Ease.OutCubic))
                .Join(t.DOScale(bubbleSize, flyTime).SetEase(Ease.OutBack))
                .AppendInterval(UnityEngine.Random.Range(0f, 0.15f));
            for (int f = 1; f < frames.Length; f++)
            {
                Sprite frame = frames[f];
                seq.AppendCallback(() => sr.sprite = frame).AppendInterval(popFrameTime);
            }
            seq.OnComplete(() => Release(sr));
        }
    }

    private static SpriteRenderer Get()
    {
        while (pool.Count > 0)
        {
            SpriteRenderer pooled = pool.Pop();
            if (pooled == null) continue; // 씬이 바뀌며 지워짐
            pooled.gameObject.SetActive(true);
            return pooled;
        }

        if (poolRoot == null) poolRoot = new GameObject("Bubble Burst Pool").transform;
        var go = new GameObject("Bubble");
        go.transform.SetParent(poolRoot, false);
        return go.AddComponent<SpriteRenderer>();
    }

    private static void Release(SpriteRenderer sr)
    {
        if (sr == null) return;
        sr.gameObject.SetActive(false);
        pool.Push(sr);
    }
}

// 월드에 잠깐 떠올랐다 사라지는 글자 (로컬 연출, 동기화 없음). 예) 방어막으로 막았을 때 "막음!"
[Serializable]
public class FloatingText
{
    [SerializeField] private TMP_FontAsset font;   // 비워 두면 TMP 기본 폰트 (한글이 없을 수 있음)
    [SerializeField] private Material fontMaterial; // 외곽선 머티리얼 (선택)
    [SerializeField] private float fontSize = 5f;
    [SerializeField] private float rise = 0.9f;     // 떠오르는 높이 (월드 단위)
    [SerializeField] private float duration = 0.8f;
    [SerializeField] private int sortingOrder = 30;

    private static readonly Stack<TextMeshPro> pool = new();
    private static Transform poolRoot;

    public void Play(Vector3 position, string text, Color color)
    {
        if (Application.isBatchMode) return;

        TextMeshPro tmp = Get();
        if (font != null) tmp.font = font;
        if (fontMaterial != null) tmp.fontSharedMaterial = fontMaterial;
        tmp.fontSize = fontSize;
        tmp.text = text;
        tmp.color = color;
        tmp.alpha = 1f;
        tmp.sortingOrder = sortingOrder;

        Transform t = tmp.transform;
        t.position = position;
        t.localScale = Vector3.one * 0.4f;
        DOTween.Sequence().SetLink(tmp.gameObject)
            .Append(t.DOScale(1f, 0.18f).SetEase(Ease.OutBack, 3f))
            .Join(t.DOMoveY(position.y + rise, duration).SetEase(Ease.OutQuad))
            .Insert(duration * 0.55f, tmp.DOFade(0f, duration * 0.45f))
            .OnComplete(() => Release(tmp));
    }

    private static TextMeshPro Get()
    {
        while (pool.Count > 0)
        {
            TextMeshPro pooled = pool.Pop();
            if (pooled == null) continue;
            pooled.gameObject.SetActive(true);
            return pooled;
        }

        if (poolRoot == null) poolRoot = new GameObject("Floating Text Pool").transform;
        var go = new GameObject("Floating Text");
        go.transform.SetParent(poolRoot, false);
        var tmp = go.AddComponent<TextMeshPro>();
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.textWrappingMode = TextWrappingModes.NoWrap;
        tmp.rectTransform.sizeDelta = new Vector2(6f, 2f);
        return tmp;
    }

    private static void Release(TextMeshPro tmp)
    {
        if (tmp == null) return;
        tmp.gameObject.SetActive(false);
        pool.Push(tmp);
    }
}
