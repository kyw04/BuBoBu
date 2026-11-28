using System.Collections.Generic;
using UnityEngine;

public enum BulletStatType
{
    Speed,
    Range,
    UpRange,
    LifTime,
    Size
}

// 총알 프리팹에 붙으면 그 총알의 스탯, 총(Gun)에 붙으면 증강으로 얻은 총알 스탯 보너스를 모아 두는 곳
// 총에 붙은 쪽은 쏠 때 보너스만 총알에 복사되므로, 총알 프리팹이 바뀌어도 "새 총알 기본값 + 보너스"가 됨
[System.Serializable]
public class BulletStats : StatContainer<BulletStatType>
{
    [SerializeField] private Dictionary<BulletStatType, float> defaultStats = new();
    private BulletStats defaultsSource; // 설정되면 자기 기본값 대신 이 스탯(지금 쏘는 총알 프리팹)의 기본값을 씀

    protected override IReadOnlyDictionary<BulletStatType, float> DefaultStats
        => defaultsSource != null ? defaultsSource.defaultStats : defaultStats;

    // 총에 붙은 BulletStats가 지금 쏘는 총알 프리팹의 기본값을 따르게 함 (null이면 자기 기본값)
    public void UseDefaultsOf(BulletStats source) => defaultsSource = source == this ? null : source;
    protected override float FallbackDefault(BulletStatType type) => type == BulletStatType.Size ? 1f : 0f;
}