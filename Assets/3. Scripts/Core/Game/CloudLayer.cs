using System.Collections.Generic;
using UnityEngine;

// 맵 프리팹에 붙이면 영역(area) 안에서 구름이 한쪽으로 흘러감. 화면 밖으로 나간 구름은 반대쪽에서 새 모양/높이/크기로 다시 나옴
// 연출 전용이라 동기화하지 않음 (클라이언트마다 따로 돎). 앞/뒤 구름층을 나누려면 이 컴포넌트를 여러 개 붙이고 정렬 순서를 다르게 줌
public class CloudLayer : MonoBehaviour
{
    private enum Direction
    {
        Right = 1,
        Left = -1
    }

    [Header("모양")]
    [SerializeField] private Sprite[] sprites;
    [SerializeField, Min(0)] private int count = 6;
    [SerializeField] private Vector2 scaleRange = new(2f, 3.5f);
    [SerializeField] private Color color = Color.white;

    [Header("움직임")]
    [SerializeField] private Direction direction = Direction.Right;
    [SerializeField] private Vector2 speedRange = new(0.3f, 0.8f); // 초당 이동 거리
    [SerializeField] private bool smallerIsSlower = true;          // 작은 구름일수록 느리게 (멀리 있는 느낌)

    [Header("영역 (이 오브젝트 기준)")]
    [SerializeField] private Vector2 areaCenter = new(0f, 5.5f);
    [SerializeField] private Vector2 areaSize = new(40f, 7f);

    [Header("정렬")]
    [SerializeField] private string sortingLayerName = "Default";
    [SerializeField] private int sortingOrder = -10; // 타일맵(0)보다 뒤

    private class Cloud
    {
        public Transform Transform;
        public SpriteRenderer Renderer;
        public float Speed;
    }

    private readonly List<Cloud> clouds = new();

    private void Start()
    {
        // 데디 서버는 화면을 그리지 않으므로 만들지 않음
        if (Application.isBatchMode || sprites == null || sprites.Length == 0) return;

        for (int i = 0; i < count; i++)
        {
            var go = new GameObject($"Cloud {i}");
            go.transform.SetParent(transform, false);

            var cloud = new Cloud { Transform = go.transform, Renderer = go.AddComponent<SpriteRenderer>() };
            cloud.Renderer.sortingLayerName = sortingLayerName;
            cloud.Renderer.sortingOrder = sortingOrder;
            cloud.Renderer.color = color;
            clouds.Add(cloud);

            // 처음에는 영역 전체에 흩어 놓아서 시작부터 하늘이 비어 보이지 않게 함
            Randomize(cloud, Random.Range(-areaSize.x / 2f, areaSize.x / 2f));
        }
    }

    private void Update()
    {
        float sign = (float)direction;
        float halfWidth = areaSize.x / 2f;

        foreach (Cloud cloud in clouds)
        {
            Vector3 pos = cloud.Transform.localPosition;
            pos.x += cloud.Speed * sign * Time.deltaTime;
            cloud.Transform.localPosition = pos;

            // 구름이 영역 끝을 완전히 넘어가면 반대쪽 끝 밖에서 다시 시작
            float cloudHalf = HalfWidth(cloud);
            float offset = (pos.x - areaCenter.x) * sign;
            if (offset > halfWidth + cloudHalf)
                Randomize(cloud, -(halfWidth + cloudHalf) * sign, wrapped: true);
        }
    }

    // x: 영역 중심 기준 위치. wrapped면 새 크기에 맞춰 화면 밖에서 시작하도록 다시 맞춤
    private void Randomize(Cloud cloud, float x, bool wrapped = false)
    {
        cloud.Renderer.sprite = sprites[Random.Range(0, sprites.Length)];
        cloud.Renderer.flipX = Random.value < 0.5f;

        float t = Random.value;
        float scale = Mathf.Lerp(scaleRange.x, scaleRange.y, t);
        cloud.Transform.localScale = new Vector3(scale, scale, 1f);
        cloud.Speed = Mathf.Lerp(speedRange.x, speedRange.y, smallerIsSlower ? t : Random.value);

        if (wrapped)
            x = -(areaSize.x / 2f + HalfWidth(cloud)) * (float)direction;

        float y = Random.Range(-areaSize.y / 2f, areaSize.y / 2f);
        cloud.Transform.localPosition = new Vector3(areaCenter.x + x, areaCenter.y + y, 0f);
    }

    private static float HalfWidth(Cloud cloud)
        => cloud.Renderer.sprite != null ? cloud.Renderer.sprite.bounds.extents.x * cloud.Transform.localScale.x : 0f;

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(0.6f, 0.85f, 1f, 0.8f);
        Gizmos.matrix = transform.localToWorldMatrix;
        Gizmos.DrawWireCube(areaCenter, areaSize);
    }
}
