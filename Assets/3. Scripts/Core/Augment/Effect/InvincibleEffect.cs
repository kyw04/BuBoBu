using System;
using UnityEngine;

// 대상을 무적으로 만듦. 무적인 동안에는 어떤 공격도 데미지를 받지 않고, 피격 무시 횟수도 쓰지 않음
// 예) OnHitIgnoredTrigger + InvincibleEffect(Timed 1초): 피격을 막으면 1초 무적
[Serializable]
public class InvincibleEffect : IAugmentEffect
{
    [SerializeField] private AugmentSubject subject = AugmentSubject.Caster; // 무적이 될 대상
    [SerializeField] private StatDuration duration = StatDuration.Timed;
    [SerializeField, Min(0.1f)] private float seconds = 1f; // duration == Timed 일 때 무적 시간

    public void Apply(AugmentContext context)
    {
        Entity entity = context.Get(subject);
        if (entity == null) return;

        entity.AddInvincible(duration, seconds);
    }
}
