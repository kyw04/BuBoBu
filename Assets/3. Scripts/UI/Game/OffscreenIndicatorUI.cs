using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// 화면 밖에 있는 다른 플레이어 방향으로 화면 가장자리에 화살표를 띄움 (팀 색으로 칠함)
// 게임 캔버스(Screen Space - Overlay)에 붙이고, 꺼 둔 화살표 템플릿을 연결해서 씀. 화살표 그림은 오른쪽을 가리키게 그림
public class OffscreenIndicatorUI : MonoBehaviour
{
    [SerializeField] private GameManager game;
    [SerializeField] private Camera worldCamera;          // 비우면 Camera.main
    [SerializeField] private RectTransform area;          // 화살표가 놓일 영역 (보통 캔버스 전체)
    [SerializeField] private Image indicatorTemplate;     // 꺼 둔 화살표 템플릿. 피벗은 가운데
    [SerializeField] private float edgePadding = 40f;     // 화면 가장자리에서 안쪽으로 띄울 거리 (캔버스 단위)
    [SerializeField] private float screenMargin = 0.02f;  // 플레이어가 화면 끝에서 이만큼(화면 비율) 안쪽에 있어야 보이는 걸로 침
    [SerializeField] private bool enemiesOnly = false;    // 켜면 상대 팀만 표시
    [SerializeField] private Vector2 distanceScale = new(1f, 0.6f); // 가까울 때 / 멀 때 화살표 크기
    [SerializeField] private float farDistance = 30f;     // 이 거리 이상이면 가장 작게

    private readonly List<Image> pool = new();

    private void LateUpdate()
    {
        int used = 0;
        Camera cam = worldCamera != null ? worldCamera : Camera.main;

        if (cam != null && game != null && game.Object && game.Object.IsValid && game.Phase == GamePhase.Playing)
        {
            Entity local = FindLocal();
            foreach (Entity entity in game.Players)
            {
                if (!ShouldShow(entity, local)) continue;
                if (TryPlace(GetIndicator(used), cam, entity))
                    used++;
            }
        }

        for (int i = used; i < pool.Count; i++)
            pool[i].gameObject.SetActive(false);
    }

    private bool ShouldShow(Entity entity, Entity local)
    {
        if (entity == null || !entity.Object || !entity.Object.IsValid || entity.IsDead) return false;
        if (entity == local) return false;
        if (enemiesOnly && local != null && entity.Team == local.Team) return false;
        return true;
    }

    // 화면 안에 보이면 false. 화면 밖이면 화면 가운데에서 그 플레이어 쪽으로 쏜 선이 가장자리와 만나는 곳에 놓음
    private bool TryPlace(Image indicator, Camera cam, Entity entity)
    {
        Vector3 viewport = cam.WorldToViewportPoint(entity.transform.position);
        bool inside = viewport.z > 0f
                      && viewport.x > screenMargin && viewport.x < 1f - screenMargin
                      && viewport.y > screenMargin && viewport.y < 1f - screenMargin;
        if (inside) return false;

        Vector2 size = area.rect.size;
        Vector2 dir = new((viewport.x - 0.5f) * size.x, (viewport.y - 0.5f) * size.y);
        if (viewport.z < 0f) dir = -dir; // 카메라 뒤쪽이면 방향이 뒤집혀 나옴 (2D에서는 거의 없음)
        if (dir.sqrMagnitude < 0.0001f) return false;

        Vector2 half = size / 2f - Vector2.one * edgePadding;
        float t = Mathf.Min(
            Mathf.Abs(dir.x) > 0.0001f ? half.x / Mathf.Abs(dir.x) : float.MaxValue,
            Mathf.Abs(dir.y) > 0.0001f ? half.y / Mathf.Abs(dir.y) : float.MaxValue);

        RectTransform rect = indicator.rectTransform;
        rect.anchoredPosition = dir * t;
        rect.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg);

        // 화면 가장자리에서 멀수록 작게
        Vector3 edgeWorld = cam.ViewportToWorldPoint(new Vector3(Mathf.Clamp01(viewport.x), Mathf.Clamp01(viewport.y), viewport.z));
        float distance = Vector2.Distance(edgeWorld, entity.transform.position);
        float scale = Mathf.Lerp(distanceScale.x, distanceScale.y, farDistance > 0f ? distance / farDistance : 0f);
        rect.localScale = Vector3.one * scale;

        indicator.color = TeamColor(entity);
        indicator.gameObject.SetActive(true);
        return true;
    }

    private Image GetIndicator(int index)
    {
        while (pool.Count <= index)
        {
            Image image = Instantiate(indicatorTemplate, area);
            image.rectTransform.anchorMin = image.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            image.raycastTarget = false;
            pool.Add(image);
        }
        return pool[index];
    }

    private Entity FindLocal()
    {
        foreach (Entity entity in game.Players)
        {
            if (entity != null && entity.Object && entity.Object.IsValid && entity.Object.HasInputAuthority)
                return entity;
        }
        return null;
    }

    private static Color TeamColor(Entity entity)
    {
        var colorTag = entity.GetComponentInChildren<Player.PlayerColorTag>();
        return colorTag != null ? colorTag.GetTeamColor(entity.Team) : Color.white;
    }
}
