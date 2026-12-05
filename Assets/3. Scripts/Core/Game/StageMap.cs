using System;
using UnityEngine;
using Random = UnityEngine.Random;

// 맵 프리팹 루트에 붙이는 컴포넌트. 맵마다 스카이박스, 팀별 스폰 위치, 카메라가 벗어나지 못하는 범위를 가짐
// GameManager가 라운드마다 목록에서 하나를 뽑아 생성함
public class StageMap : MonoBehaviour
{
    [SerializeField] private Material skybox;
    [SerializeField] private Transform[] team1SpawnPoints;
    [SerializeField] private Transform[] team2SpawnPoints;
    // 카메라가 보여 줄 수 있는 범위. 물리에 영향이 없도록 꺼 둔 BoxCollider2D(오프셋 없이 오브젝트 위치를 중심으로) 또는 PolygonCollider2D
    [SerializeField] private Collider2D cameraBounds;

    public Material Skybox => skybox;
    public Collider2D CameraBounds => cameraBounds;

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
