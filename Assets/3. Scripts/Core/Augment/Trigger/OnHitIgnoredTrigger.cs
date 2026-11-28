using System;

// 피격 무시로 공격을 막을 때마다 발동. Target = 공격한 플레이어 (없으면 자신)
[Serializable]
public class OnHitIgnoredTrigger : IAugmentTrigger
{
    private Entity owner;
    private Action<AugmentContext> fire;

    public void Bind(Entity owner, Action<AugmentContext> fire)
    {
        this.owner = owner;
        this.fire = fire;
        owner.HitIgnored += OnHitIgnored;
    }

    public void Unbind(Entity owner)
    {
        owner.HitIgnored -= OnHitIgnored;
        this.owner = null;
        fire = null;
    }

    private void OnHitIgnored(Entity attacker)
    {
        fire?.Invoke(new AugmentContext { Caster = owner, Target = attacker != null ? attacker : owner });
    }
}
