using Fusion;
using UnityEngine;

namespace Player
{
    public class PlayerColorTag : NetworkBehaviour
    {
        [SerializeField] private SpriteRenderer[] tintSpriteRenderers;
        [SerializeField] private Color team1Color = new(0.3f, 0.6f, 1f);
        [SerializeField] private Color team2Color = new(1f, 0.35f, 0.35f);
        private Entity entity;

        private int shownTeam = -1;

        // 팀 색 (총알 등 플레이어가 만든 것도 같은 색을 쓰도록 공개)
        public Color GetTeamColor(int team) => team == 0 ? team1Color : team2Color;

        public override void Spawned()
        {
            entity = GetComponentInParent<Entity>();
        }

        public override void Render()
        {
            if (tintSpriteRenderers == null || entity == null ||
                entity.Team == shownTeam) return;
            
            shownTeam = entity.Team;
            foreach (var tintSpriteRenderer in tintSpriteRenderers)
                tintSpriteRenderer.color = GetTeamColor(shownTeam);
        }
    }
}
