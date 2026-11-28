using System;
using UnityEngine;

// 대상이 공중에 있는지(또는 땅에 있는지) 확인
// 예) OnBeforeHitTrigger + AirborneCondition(Target) + OneBulletStatEffect(damagePercent 50): 공중에 있는 적에게 데미지 50% 증가
[Serializable]
public class AirborneCondition : IAugmentCondition
{
    [SerializeField] private AugmentSubject subject = AugmentSubject.Target; // 확인할 대상
    [SerializeField] private bool airborne = true; // true: 공중에 있을 때 / false: 땅에 있을 때

    public bool Condition(AugmentContext context)
    {
        Entity entity = context.Get(subject);
        return entity != null && !entity.IsDead && entity.IsAirborne == airborne;
    }
}
