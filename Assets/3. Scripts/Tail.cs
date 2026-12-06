using Fusion;
using UnityEngine;
using UnityEngine.Serialization;

// 플레이어를 따라오는 꼬리 (순수 연출)
// FixedUpdateNetwork는 다른 플레이어(프록시)에서는 돌지 않으므로 모든 클라이언트에서 도는 Render에서 갱신
// 꼬리 두께와 오프셋은 플레이어 크기(크기 증강 등으로 바뀌는 스케일)에 맞춰 같이 커지고 작아짐
[RequireComponent(typeof(LineRenderer))]
public class Tail : NetworkBehaviour
{
    [SerializeField] private float speed;
    [SerializeField] private float snapDistance = 3f; // 이보다 멀어지면 순간이동(스폰/부활)으로 보고 꼬리를 바로 붙임 (크기 1 기준)
    [FormerlySerializedAs("tailOffset")]
    [SerializeField] private Vector3 offset; // 꼬리 전체(0번·1번 위치)를 옮기는 월드 좌표 오프셋 (크기 1 기준)

    private LineRenderer lineRenderer;
    private Vector3 tailPos;
    private Vector3 velocity = Vector3.zero;
    private float baseWidth; // 크기 1일 때의 꼬리 두께 배율
    private float baseScale; // 크기 1일 때 이 오브젝트의 월드 스케일

    // 지금 플레이어 크기 (크기 1이면 1)
    private float SizeScale => baseScale > 0f ? Mathf.Abs(transform.lossyScale.x) / baseScale : 1f;

    private void Awake()
    {
        lineRenderer = GetComponent<LineRenderer>();
        lineRenderer.positionCount = 2;
        baseWidth = lineRenderer.widthMultiplier;
        baseScale = Mathf.Abs(transform.lossyScale.x); // 스폰 전(크기 증강 적용 전) 프리팹 스케일
    }

    public override void Spawned()
    {
        Snap(); // 스폰 위치에서 시작
    }

    public override void Render()
    {
        Vector3 head = transform.position;
        float size = SizeScale;
        lineRenderer.widthMultiplier = baseWidth * size;
        Vector3 scaledOffset = offset * size;
        float snap = snapDistance * Mathf.Max(size, 1f); // 커진 플레이어는 꼬리도 길어지므로 붙이는 거리도 늘림

        if ((tailPos - head).sqrMagnitude > snap * snap)
        {
            Snap();
            return;
        }

        if ((tailPos - head).sqrMagnitude >= 0.0001f)
            tailPos = Vector3.SmoothDamp(tailPos, head, ref velocity, speed * Time.deltaTime);

        lineRenderer.SetPosition(0, head + scaledOffset);
        lineRenderer.SetPosition(1, tailPos + scaledOffset);
    }

    private void Snap()
    {
        tailPos = transform.position;
        velocity = Vector3.zero;
        Vector3 scaledOffset = offset * SizeScale;
        lineRenderer.SetPosition(0, tailPos + scaledOffset);
        lineRenderer.SetPosition(1, tailPos + scaledOffset);
    }
}
