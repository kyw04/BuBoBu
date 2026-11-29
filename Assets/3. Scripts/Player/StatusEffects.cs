using Fusion;
using UnityEngine;

// 맞은 플레이어에게 걸리는 상태 효과 (감속, 스턴). 서버에서만 걸고, 다시 걸리면 누적 없이 시간만 새로 시작
public class StatusEffects : NetworkBehaviour
{
    [Networked] private TickTimer SlowTimer { get; set; }
    [Networked] private float SlowAmount { get; set; }
    [Networked] private TickTimer StunTimer { get; set; }

    public bool IsStunned => Object != null && StunTimer.IsRunning && !StunTimer.Expired(Runner);
    public float CurrentSlow => Object != null && SlowTimer.IsRunning && !SlowTimer.Expired(Runner) ? SlowAmount : 0f;

    // 서버 전용: 이동속도를 amount만큼 seconds초 동안 줄임. 감속 중에 또 맞으면 더 큰 값으로, 시간은 새로 시작
    public void ApplySlow(float amount, float seconds)
    {
        if (!HasStateAuthority || amount <= 0f || seconds <= 0f) return;

        SlowAmount = CurrentSlow > 0f ? Mathf.Max(SlowAmount, amount) : amount;
        SlowTimer = TickTimer.CreateFromSeconds(Runner, seconds);
    }

    // 서버 전용: seconds초 동안 이동·점프·사격 불가. 스턴 중에 또 맞으면 시간만 새로 시작
    public void ApplyStun(float seconds)
    {
        if (!HasStateAuthority || seconds <= 0f) return;

        StunTimer = TickTimer.CreateFromSeconds(Runner, seconds);
    }

    // 서버 전용: 부활/라운드 시작 때 모든 상태 효과 제거
    public void Clear()
    {
        if (!HasStateAuthority) return;

        SlowTimer = TickTimer.None;
        SlowAmount = 0f;
        StunTimer = TickTimer.None;
    }
}
