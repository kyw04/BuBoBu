using System;

// 내 총알이 상대에게 맞기 직전에 발동. Target = 맞을 상대, Bullet = 맞는 총알
// 데미지가 들어가기 전이므로 OneBulletStatEffect의 damagePercent로 이번 공격의 데미지를 바꿀 수 있음
// (데미지가 들어간 뒤에 발동하는 것은 OnHitTrigger)
[Serializable]
public class OnBeforeHitTrigger : IAugmentTrigger
{
    private Entity owner;
    private Action<AugmentContext> fire;

    public void Bind(Entity owner, Action<AugmentContext> fire)
    {
        this.owner = owner;
        this.fire = fire;
        owner.BulletHitting += OnBulletHitting;
    }

    public void Unbind(Entity owner)
    {
        owner.BulletHitting -= OnBulletHitting;
        this.owner = null;
        fire = null;
    }

    private void OnBulletHitting(Bullet bullet, Entity target)
    {
        fire?.Invoke(new AugmentContext { Caster = owner, Target = target, Bullet = bullet });
    }
}
