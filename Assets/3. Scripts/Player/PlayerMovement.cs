using Fusion;
using UnityEngine;
using UnityEngine.Tilemaps;

namespace Player
{
    // Runs after PlayerInputReader (-100) so Move/AimPoint are current this tick.
    // The gun is not a facing target: Gun rotates itself toward AimPoint (see Gun.Aim).
    [RequireComponent(typeof(Rigidbody2D))]
    [RequireComponent(typeof(PlayerInputReader))]
    [RequireComponent(typeof(IMoveStat))]
    [DefaultExecutionOrder(-50)]
    public class PlayerMovement : NetworkBehaviour
    {
        [SerializeField] private float moveAcceleration = 50f;
        [SerializeField] private float gravity = -20f;
        [SerializeField] private Transform groundCheck;
        [SerializeField] private float groundCheckRadius = 0.15f;
        [SerializeField] private LayerMask groundLayer;
        [SerializeField] private SpriteRenderer spriteRenderer;
        // maxFallSpeed * Runner.DeltaTime must stay below groundCheckRadius to avoid tunneling through the ground on landing.
        [SerializeField, Min(0f)] private float maxFallSpeed = 8f;
        [SerializeField] private Transform[] facingTargets;
        [SerializeField, Range(0f, 1f)] private float wallNormalThreshold = 0.7f;

        [Header("Ground Tiles")]
        [SerializeField] private TileBase waterTile; // 밟으면 미끄러짐
        [SerializeField] private TileBase cloudTile; // 밟으면 자동으로 높이 튕김
        [SerializeField, Range(0f, 1f)] private float waterAccelerationMultiplier = 0.15f; // 물 위에서 가속/감속 비율 (낮을수록 미끄러움)
        [SerializeField, Min(0f)] private float cloudJumpMultiplier = 1.5f; // 구름 점프력 = 점프력 x 이 값

        [Header("Effects")]
        [SerializeField] private EffectData jumpEffect;
        [SerializeField] private EffectData moveEffect; // 땅에서 이동 중 일정 간격으로 재생 (발소리·먼지)
        [SerializeField, Min(0.05f)] private float moveEffectInterval = 0.3f;
        [SerializeField, Min(0f)] private float moveEffectMinSpeed = 0.5f;

        [Networked] private NetworkBool IsFacingLeft { get; set; }

        private Rigidbody2D rb;
        private PlayerInputReader inputReader;
        private PlayerAnimator animator;
        private IMoveStat stat;
        private StatusEffects status; // 감속·스턴 (없으면 무시)

        private float jumpingCount = 0;
        private float[] facingTargetBaseX;
        private readonly ContactPoint2D[] wallContacts = new ContactPoint2D[8];
        private ContactFilter2D wallContactFilter;
        private int shownJumpCount;
        private float moveEffectTimer;
        private PhysicsMaterial2D slipperyMaterial; // 물 위에서 쓰는 마찰 0 재질
        private PhysicsMaterial2D defaultMaterial;
        private readonly Collider2D[] groundHits = new Collider2D[4];

        private enum GroundTile { None, Water, Cloud }

        public Transform Foot => groundCheck;
        // 서버는 방마다 별도 물리 씬을 쓰므로(Multi-Peer) 전역 Physics2D 대신 러너의 물리 씬으로 검사
        public bool IsGrounded => Runner.GetPhysicsScene2D().OverlapCircle(groundCheck.position, groundCheckRadius, groundLayer);
        // 땅에 닿아 있고 올라가는 중이 아님 (점프 직후 아직 발이 땅 근처인 경우는 공중으로 봄)
        public bool IsOnGround => IsGrounded && rb.linearVelocity.y <= 0.01f;

        public override void Spawned()
        {
            rb = GetComponent<Rigidbody2D>();
            rb.gravityScale = gravity / Physics2D.gravity.y;
            wallContactFilter = new ContactFilter2D { useLayerMask = true, layerMask = groundLayer };
            defaultMaterial = rb.sharedMaterial;
            slipperyMaterial = new PhysicsMaterial2D("Slippery") { friction = 0f, bounciness = 0f };

            inputReader = GetComponent<PlayerInputReader>();
            animator = GetComponentInChildren<PlayerAnimator>();
            stat = GetComponent<IMoveStat>();
            status = GetComponent<StatusEffects>();
            shownJumpCount = animator.JumpCount; // 입장 시점 이전 점프는 연출하지 않음

            facingTargetBaseX = new float[facingTargets.Length];
            for (int i = 0; i < facingTargets.Length; i++)
                facingTargetBaseX[i] = Mathf.Abs(facingTargets[i].localPosition.x);
            ApplyFacing();
        }

        public override void FixedUpdateNetwork()
        {
            if (!inputReader.HasInput) return;

            bool stunned = status != null && status.IsStunned;
            float moveX = stunned ? 0f : inputReader.Move.x; // 스턴 중에는 움직이지 못함 (중력은 그대로)
            if (IsTouchingWall(moveX))
                moveX = 0f; // 벽 쪽으로 미는 힘이 마찰로 작용해 벽에 붙지 않도록 입력 무시

            bool grounded = IsOnGround;
            GroundTile groundTile = grounded ? GetGroundTile() : GroundTile.None;
            bool onWater = groundTile == GroundTile.Water;
            ApplySlippery(onWater);

            float moveSpeed = Mathf.Max(0f, stat.MoveSpeed - (status != null ? status.CurrentSlow : 0f)); // 감속 적용
            float speedDiff = moveX * moveSpeed - rb.linearVelocity.x;
            float acceleration = onWater ? moveAcceleration * waterAccelerationMultiplier : moveAcceleration; // 물 위에서는 천천히 붙고 천천히 멈춤
            rb.AddForce(Vector2.right * (speedDiff * acceleration), ForceMode2D.Force);
            animator.MoveSpeed = Mathf.Abs(rb.linearVelocity.x);

            if (grounded)
                jumpingCount = 0;

            if (groundTile == GroundTile.Cloud)
            {
                // 구름에 닿으면 입력과 상관없이 높이 튕김. 튕긴 점프는 점프 횟수를 쓰지 않음
                grounded = false;
                Jump(cloudJumpMultiplier);
                jumpingCount = 0;
            }
            else if (!stunned && inputReader.JumpPressed && jumpingCount < stat.JumpCount)
            {
                grounded = false;
                Jump();
            }
            animator.IsGrounded = grounded;

            if (rb.linearVelocity.y < -maxFallSpeed)
                rb.linearVelocity = new Vector2(rb.linearVelocity.x, -maxFallSpeed);

            float aimOffsetX = inputReader.AimPoint.x - transform.position.x;
            if (aimOffsetX != 0f)
                IsFacingLeft = aimOffsetX < 0f;
            ApplyFacing();
        }

        private bool IsTouchingWall(float moveX)
        {
            if (moveX == 0f) return false;

            int count = rb.GetContacts(wallContactFilter, wallContacts);
            for (int i = 0; i < count; i++)
            {
                Vector2 normal = wallContacts[i].normal;
                // 노멀이 거의 수평이고 입력 방향과 반대면 그 방향의 벽에 닿아 있는 것
                if (Mathf.Abs(normal.x) > wallNormalThreshold && normal.x * moveX < 0f)
                    return true;
            }
            return false;
        }

        public void Jump() => Jump(1f);

        private void Jump(float powerMultiplier)
        {
            animator.JumpCount++;
            jumpingCount++;
            rb.linearVelocity = new Vector2(rb.linearVelocity.x, 0f);
            rb.AddForce(Vector2.up * (stat.JumpPower * powerMultiplier), ForceMode2D.Impulse);
        }

        // 발밑 타일 종류. 발 가운데 칸을 먼저 보고, 없으면 발 양 끝 칸을 봄
        private GroundTile GetGroundTile()
        {
            if (waterTile == null && cloudTile == null) return GroundTile.None;

            int count = Runner.GetPhysicsScene2D().OverlapCircle(groundCheck.position, groundCheckRadius, groundHits, groundLayer);
            Vector3 foot = groundCheck.position + Vector3.down * groundCheckRadius;
            for (int i = 0; i < count; i++)
            {
                Tilemap tilemap = groundHits[i].GetComponent<Tilemap>();
                if (tilemap == null) continue;

                GroundTile result = GetTileAt(tilemap, foot);
                if (result == GroundTile.None) result = GetTileAt(tilemap, foot + Vector3.left * groundCheckRadius);
                if (result == GroundTile.None) result = GetTileAt(tilemap, foot + Vector3.right * groundCheckRadius);
                if (result != GroundTile.None) return result;
            }
            return GroundTile.None;
        }

        private GroundTile GetTileAt(Tilemap tilemap, Vector3 worldPosition)
        {
            TileBase tile = tilemap.GetTile(tilemap.WorldToCell(worldPosition));
            if (tile == null) return GroundTile.None;
            if (tile == cloudTile) return GroundTile.Cloud;
            if (tile == waterTile) return GroundTile.Water;
            return GroundTile.None;
        }

        // 물 위에서는 마찰을 없애 미끄러지게 함
        private void ApplySlippery(bool slippery)
        {
            PhysicsMaterial2D material = slippery ? slipperyMaterial : defaultMaterial;
            if (rb.sharedMaterial != material)
                rb.sharedMaterial = material;
        }

        public override void Render()
        {
            ApplyFacing();
            UpdateEffects();
        }

        // 점프 횟수/이동 속도는 PlayerAnimator가 동기화하므로 그 값을 보고 모든 클라이언트에서 연출
        private void UpdateEffects()
        {
            if (animator.JumpCount != shownJumpCount)
            {
                shownJumpCount = animator.JumpCount;
                jumpEffect.Play(groundCheck.position);
            }

            if (!animator.IsGrounded || animator.MoveSpeed < moveEffectMinSpeed)
            {
                moveEffectTimer = 0f;
                return;
            }

            moveEffectTimer -= Time.deltaTime;
            if (moveEffectTimer > 0f) return;

            moveEffectTimer = moveEffectInterval;
            moveEffect.Play(groundCheck.position);
        }

        private void ApplyFacing()
        {
            bool left = IsFacingLeft;
            for (int i = 0; i < facingTargets.Length; i++)
            {
                Transform t = facingTargets[i];
                Vector3 pos = t.localPosition;
                pos.x = left ? -facingTargetBaseX[i] : facingTargetBaseX[i];
                t.localPosition = pos;
                t.localRotation = Quaternion.Euler(0f, left ? 180f : 0f, 0f);
            }
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = Color.darkGreen;
            Gizmos.DrawWireSphere(groundCheck.position, groundCheckRadius);
        }
    }
}
