using Unity.Cinemachine;
using UnityEngine;

// 게임 씬의 Cinemachine 카메라(Impulse Listener 있음)에 붙음. 로컬 화면만 흔듦 (네트워크 동기화 없음)
// 호출하는 쪽에서 "내 화면에 보여줄 일인지"(내가 쏨/맞힘/맞음)를 판단해서 부름
[RequireComponent(typeof(CinemachineImpulseSource))]
public class CameraShake : MonoBehaviour
{
    private static CameraShake instance;
    private CinemachineImpulseSource source;

    private void Awake()
    {
        instance = this;
        source = GetComponent<CinemachineImpulseSource>();
    }

    private void OnDestroy()
    {
        if (instance == this)
            instance = null;
    }

    // strength: 흔들림 세기(대략 월드 단위 이동 거리). 0 이하면 흔들지 않음
    public static void Shake(float strength)
    {
        if (strength <= 0f || instance == null || Application.isBatchMode) return;

        // 2D라서 Z는 빼고, 매번 방향을 바꿔 같은 쪽으로만 튀지 않게 함
        Vector2 direction = Random.insideUnitCircle.normalized;
        if (direction == Vector2.zero) direction = Vector2.down;
        instance.source.GenerateImpulseWithVelocity(direction * strength);
    }
}
