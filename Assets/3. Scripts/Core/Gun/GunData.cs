using System.Collections.Generic;
using UnityEngine;

// 총 증강으로 고를 수 있는 총. 고르면 플레이어의 Gun에 기본 스탯과 모양을 덮어씀
[CreateAssetMenu(fileName = "Gun", menuName = "BuBoBu/Gun/Gun Data")]
public class GunData : ScriptableObject
{
    [SerializeField] private string displayName;
    [SerializeField, TextArea] private string description;
    [Header("총 모양 (플레이어 손, 상단 플레이어 칸, 총 선택 카드)")]
    [SerializeField, UnityEngine.Serialization.FormerlySerializedAs("sprite")]
    private Sprite baseSprite;  // 베이스(원래 색). 비우면 기본 총의 베이스 유지
    [SerializeField] private Sprite tintSprite; // 팀 색이 입혀지는 부분. 비우면 기본 총의 틴트 유지
    [SerializeField] private Dictionary<GunStatType, float> stats = new(); // 여기 없는 스탯은 기본 총 값 사용

    public string DisplayName => displayName;
    public string Description => description;
    public Sprite BaseSprite => baseSprite;
    public Sprite TintSprite => tintSprite;
    public IReadOnlyDictionary<GunStatType, float> Stats => stats;
}
