using System;
using Fusion;
using UnityEngine;

// 지금 쏘는 총알의 속성(Gun.CurrentAura)에 맞는 이펙트만 발밑에 켬. 모든 클라이언트에서 Render로 갱신
public class BulletAuraDisplay : NetworkBehaviour
{
    [Serializable]
    private struct Entry
    {
        public BulletAura aura;
        public GameObject target; // 발밑 이펙트 (Player 자식, 기본 비활성)
    }

    [SerializeField] private Entry[] entries;

    private Entity entity;
    private BulletAura shown = (BulletAura)(-1); // 처음 Render에서 반드시 한 번 적용되도록

    public override void Spawned()
    {
        entity = GetComponent<Entity>();
        Apply(BulletAura.None);
    }

    public override void Render()
    {
        Gun gun = entity != null ? entity.Gun : null; // 총이 증강으로 바뀔 수 있으므로 매번 조회
        BulletAura aura = gun != null && !entity.IsDead ? gun.CurrentAura : BulletAura.None;
        if (aura != shown)
            Apply(aura);
    }

    private void Apply(BulletAura aura)
    {
        shown = aura;
        if (entries == null) return;
        foreach (Entry entry in entries)
        {
            if (entry.target != null)
                entry.target.SetActive(entry.aura == aura && aura != BulletAura.None);
        }
    }
}
