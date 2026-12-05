using System;
using UnityEngine;

// 대상이 총을 쏴도 탄약이 줄지 않게 함
// 예) OnReloadCompleteTrigger + TimedEffect(1초) { InfiniteAmmoEffect }: 장전한 뒤 1초 동안 탄약 소모 없음
[Serializable]
public class InfiniteAmmoEffect : ITimedAugmentEffect
{
    [SerializeField] private AugmentSubject subject = AugmentSubject.Caster; // 탄약이 줄지 않을 대상
    [SerializeField] private StatDuration duration = StatDuration.Round;

    public void Apply(AugmentContext context) => Apply(context, duration, 0f);

    // TimedEffect가 감쌀 때: 라운드 보너스로 넣고 seconds초 뒤에 되돌림
    public void ApplyTimed(AugmentContext context, float seconds) => Apply(context, StatDuration.Round, seconds);

    // seconds > 0이면 그 시간이 끝날 때 되돌림 (TimedEffect 전용)
    private void Apply(AugmentContext context, StatDuration duration, float seconds)
    {
        Entity entity = context.Get(subject);
        Gun gun = entity != null ? entity.Gun : null;
        if (gun == null) return;

        gun.AddInfiniteAmmo(duration != StatDuration.Permanent);

        // 겹쳐서 걸리면 각자 끝날 때 하나씩 풀리므로 마지막 효과가 끝날 때까지 유지
        if (seconds > 0f)
            entity.AddTimedRevert(seconds, gun.RemoveRoundInfiniteAmmo);
    }
}
