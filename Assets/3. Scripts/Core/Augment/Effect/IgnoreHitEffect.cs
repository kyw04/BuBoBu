using System;
using UnityEngine;

// 대상에게 피격 무시 횟수를 줌. 횟수가 남아 있으면 다음 공격을 데미지 없이 막고 1 소모
// 예) OnSelectTrigger + Permanent: 게임 동안 count번 무시 / IntervalTrigger + Round + maxCharges 1: 주기마다 보호막 1개 충전
[Serializable]
public class IgnoreHitEffect : IAugmentEffect
{
    [SerializeField] private AugmentSubject subject = AugmentSubject.Caster; // 피격 무시를 받을 대상
    [SerializeField, Min(1)] private int count = 1;
    [SerializeField, Min(0)] private int maxCharges = 0; // 0이면 제한 없음. 남은 전체 횟수가 이 값 이상이면 더 쌓이지 않음
    [SerializeField] private StatDuration duration = StatDuration.Permanent;
    [SerializeField, Min(0.1f)] private float seconds = 3f; // duration == Timed 일 때 유지 시간

    public void Apply(AugmentContext context)
    {
        Entity entity = context.Get(subject);
        if (entity == null) return;

        int added = entity.AddIgnoreHit(count, duration != StatDuration.Permanent, maxCharges);

        // 시간이 끝나면 아직 안 쓴 만큼 제거 (이미 소모된 횟수는 그대로)
        if (duration == StatDuration.Timed && added > 0)
            entity.AddTimedRevert(seconds, () => entity.RemoveRoundIgnoreHit(added));
    }
}
