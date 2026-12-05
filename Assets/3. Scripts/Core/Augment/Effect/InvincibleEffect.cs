using System;
using UnityEngine;

// 대상을 무적으로 만듦. 무적인 동안에는 어떤 공격도 데미지를 받지 않고, 피격 무시 횟수도 쓰지 않음
// 예) OnHitIgnoredTrigger + TimedEffect(1초) { InvincibleEffect }: 피격을 막으면 1초 무적
[Serializable]
public class InvincibleEffect : ITimedAugmentEffect
{
    [SerializeField] private AugmentSubject subject = AugmentSubject.Caster; // 무적이 될 대상
    [SerializeField] private StatDuration duration = StatDuration.Round;

    public void Apply(AugmentContext context) => Apply(context, duration, 0f);

    // TimedEffect가 감쌀 때: 라운드 보너스로 넣고 seconds초 뒤에 되돌림
    public void ApplyTimed(AugmentContext context, float seconds) => Apply(context, StatDuration.Round, seconds);

    // seconds > 0이면 그 시간이 끝날 때 되돌림 (TimedEffect 전용)
    private void Apply(AugmentContext context, StatDuration duration, float seconds)
    {
        Entity entity = context.Get(subject);
        if (entity == null) return;

        if (seconds > 0f)
            entity.AddTimedInvincible(seconds);
        else
            entity.AddInvincible(duration);
    }
}
