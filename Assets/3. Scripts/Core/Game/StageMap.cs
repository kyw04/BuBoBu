using System;
using UnityEngine;
using Random = UnityEngine.Random;

// 맵 프리팹 루트에 붙이는 컴포넌트. 맵마다 스카이박스와 팀별 스폰 위치를 가짐
// GameManager가 라운드마다 목록에서 하나를 뽑아 생성함
public class StageMap : MonoBehaviour
{
    [SerializeField] private Material skybox;
    [SerializeField] private Transform[] team1SpawnPoints;
    [SerializeField] private Transform[] team2SpawnPoints;

    public Material Skybox => skybox;

    public Transform[] GetSpawnPoints(int team)
        => (team == 0 ? team1SpawnPoints : team2SpawnPoints) ?? Array.Empty<Transform>();

    // count개 중 하나를 뽑음. 2개 이상이면 직전 맵(previous)은 제외
    public static int RollIndex(int count, int previous)
    {
        if (count <= 1) return 0;
        if (previous < 0 || previous >= count) return Random.Range(0, count);

        int index = Random.Range(0, count - 1);
        return index >= previous ? index + 1 : index;
    }
}
