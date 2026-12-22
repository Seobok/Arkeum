using System.Collections;
using System.Collections.Generic;
using Arkeum.Production.Gameplay.Actors;
using Arkeum.Production.Gameplay.Map;
using Arkeum.Production.Gameplay.Run;
using Arkeum.Production.Infrastructure.Settings;
using UnityEngine;

namespace Arkeum.Production.Presentation.World
{
    public sealed class WorldPresenter : MonoBehaviour
    {
        private const float CameraZ = -10f;
        private const int RunVisionRange = 5;
        private const int UnexploredFogSortingOrder = 100;
        private const int ExploredFogSortingOrder = 99;

        [SerializeField] private HubArt hubArt;
        [SerializeField] private WorldVisualSet visualSet;

        private Bounds hubBounds;
        private bool snapHubCamera;
        private Vector3 hubVelocity;
        [SerializeField] private GameObject shopShelfViewPrefab;

        private readonly List<GameObject> floorViews = new List<GameObject>();
        private readonly List<GameObject> markerViews = new List<GameObject>();
        private readonly List<GameObject> fogViews = new List<GameObject>();
        private readonly Dictionary<Vector2Int, SpriteRenderer> fogRenderers = new Dictionary<Vector2Int, SpriteRenderer>();
        private readonly Dictionary<Vector2Int, Transform> shopPopupAnchors = new Dictionary<Vector2Int, Transform>();
        private readonly Dictionary<string, ActorView> actorViews = new Dictionary<string, ActorView>();
        private readonly HashSet<string> activeActorIds = new HashSet<string>();
        private readonly HashSet<Vector2Int> exploredCells = new HashSet<Vector2Int>();
        private readonly HashSet<Vector2Int> visibleCells = new HashSet<Vector2Int>();
        private readonly ProductionViewFactory viewFactory = new ProductionViewFactory();

        private Camera mainCamera;
        private Transform worldRoot;
        private Transform floorRoot;
        private Transform actorRoot;
        private Transform markerRoot;
        private Transform fogRoot;
        private Transform cameraFollowTarget;
        private ActorRepository actorRepository;
        private MapDefinition renderedFloorMap;
        private MapDefinition renderedFogMap;
        private Coroutine screenShakeRoutine;
        private Vector3 cameraShakeOffset;
        private Vector3 lastCameraBasePosition;

        public MapDefinition CurrentMap { get; private set; }
        public RunState CurrentRun { get; private set; }
        public Vector2Int HubPlayerPosition { get; private set; }
        public bool ShowEnemyPreparedTargetMarkers { get; private set; } = true;
        public Camera WorldCamera => mainCamera != null ? mainCamera : Camera.main;

        public bool TryGetShopPopupAnchor(Vector2Int shopPosition, out Vector3 worldPosition)
        {
            if (shopPopupAnchors.TryGetValue(shopPosition, out Transform anchor) && anchor != null)
            {
                worldPosition = anchor.position;
                return true;
            }

            worldPosition = default;
            return false;
        }

        public void Initialize()
        {
            EnsureCamera();
            BuildWorldRoots();
        }

        // 액터 등록
        public void SetActorRepository(ActorRepository repository)
        {
            actorRepository = repository;
        }

        // HUB 맵 등록
        public void BindHub(MapDefinition mapDefinition, Vector2Int hubPlayerPosition)
        {
            if (CurrentMap != mapDefinition)
            {
                ClearRunFogState();
                ClearFogViews();
            }

            CurrentMap = mapDefinition;
            CurrentRun = null;
            snapHubCamera = true;
            hubVelocity = Vector3.zero;
            HubPlayerPosition = hubPlayerPosition;
            MarkFloorDirtyIfMapChanged(mapDefinition);
        }

        // Run 맵 등록
        public void BindRun(RunState runState, MapDefinition mapDefinition)
        {
            if (CurrentMap != mapDefinition)
            {
                ClearRunFogState();
                ClearFogViews();
            }

            CurrentRun = runState;
            CurrentMap = mapDefinition;
            MarkFloorDirtyIfMapChanged(mapDefinition);
        }

        // 새로 그리기
        // 호출 시점 :: 허브 진입 시 / 런 시작 시 / 런 결과 출력 시 / 인터렉션 시 / 플레이어 이동 시 / 타이밍 능력 사용 시 / 타이밍 능력 종료 시 / 다음 층 이동 시 / 예측 온오프 시
        public void Refresh()
        {
            EnsureCamera();
            if (worldRoot == null)
            {
                BuildWorldRoots();
            }

            if (CurrentMap == null)
            {
                ClearAllViews();
                return;
            }

            // 바닥 타일 View
            RefreshFloor(CurrentMap);
            ClearMarkerViews();

            // 런 사용 View 새로고침
            if (CurrentRun != null && actorRepository != null)
            {
                UpdateRunFog();

                // 마커 View
                DrawMapMarkers(CurrentMap);
                DrawEnemyPreparedTargetMarkers();
                DrawRunFog(CurrentMap);

                // 액터 View
                RefreshRunActors();
                FollowRunPlayer();
                return;
            }

            // 허브 사용 View 새로고침
            if (hubArt?.pavilion == null)
            {
                DrawMapMarkers(CurrentMap);
                DrawHubMarkers();
            }
            RefreshHubPlayer();
            FollowHubPlayer();
        }

        public void UpdateHubPlayerPosition(Vector2Int hubPlayerPosition)
        {
            HubPlayerPosition = hubPlayerPosition;
        }

        public void SetShowEnemyPreparedTargetMarkers(bool show)
        {
            ShowEnemyPreparedTargetMarkers = show;
        }

        public void PlayEnemyDamageEffects(IReadOnlyList<Vector2Int> damagedCells, Vector2Int? doubleSlashCell = null)
        {
            if (damagedCells == null || damagedCells.Count == 0)
            {
                return;
            }

            if (worldRoot == null)
            {
                BuildWorldRoots();
            }

            bool playedAnyEffect = false;
            for (int i = 0; i < damagedCells.Count; i++)
            {
                Vector2Int cell = damagedCells[i];
                if (!IsRunCellVisible(cell))
                {
                    continue;
                }

                viewFactory.CreateDamageEffect(
                    markerRoot,
                    cell,
                    GetEnemyDamageEffectFrames(),
                    GetEnemyDamageEffectTint(),
                    $"EnemyDamageEffect_{cell.x}_{cell.y}_{Time.frameCount}_{i}",
                    30,
                    GetEnemyDamageEffectFrameRate(),
                    GetEnemyDamageEffectScale());
                if (doubleSlashCell == cell)
                    StartCoroutine(PlaySecondSlash(cell, CurrentMap, CurrentRun.PlayerTurnCount));
                playedAnyEffect = true;
            }

            if (playedAnyEffect)
            {
                PlayDamageScreenShake();
            }
        }

        private IEnumerator PlaySecondSlash(Vector2Int cell, MapDefinition map, int turn)
        {
            yield return new WaitForSeconds(.11f);
            if (CurrentMap != map || CurrentRun?.PlayerTurnCount != turn || markerRoot == null || !IsRunCellVisible(cell))
                yield break;

            var effect = viewFactory.CreateDamageEffect(markerRoot, cell, GetEnemyDamageEffectFrames(),
                GetEnemyDamageEffectTint(), "DoubleSlash", 31, GetEnemyDamageEffectFrameRate(), GetEnemyDamageEffectScale());
            effect.GetComponent<SpriteRenderer>().flipX = true;
        }

        public void PlayPlayerDamageFeedback()
        {
            PlayDamageScreenShake();
            GameSettingsService.TryVibrate();
        }

        private void RefreshFloor(MapDefinition map)
        {
            //같은 MapDefinition이면 바닥 재생성 X
            if (renderedFloorMap == map)
            {
                return;
            }

            ClearFloorViews();
            if (CurrentRun == null && hubArt?.pavilion != null)
            {
                var art = new GameObject("Return Landing", typeof(Grid));
                art.transform.SetParent(floorRoot, false);
                hubBounds = art.AddComponent<HubEnvironment>().Build(hubArt, map);
                floorViews.Add(art);
            }
            else
            {
                DrawFloor(map);
            }
            renderedFloorMap = map;
        }

        private void DrawFloor(MapDefinition map)
        {
            foreach (Vector2Int cell in map.WalkableCells)
            {
                floorViews.Add(viewFactory.CreateCell(
                    floorRoot,
                    cell,
                    GetFloorSprite(cell, map.RunFloor),
                    GetFloorTint(),
                    $"Cell_{cell.x}_{cell.y}",
                    scale: 1f));
            }
        }

        private void DrawMapMarkers(MapDefinition map)
        {
            // 마커 View는 항상 재생성
            // 벽, 바닥 무기, 상점 진열품, 층 출구, 적 예고 공격/이동, 허브 던전 입구

            // 벽 View
            for (int i = 0; i < map.WallCells.Count; i++)
            {
                Vector2Int wallCell = map.WallCells[i];
                markerViews.Add(viewFactory.CreateCell(
                    markerRoot,
                    wallCell,
                    GetWallSprite(),
                    GetWallTint(),
                    $"Wall_{wallCell.x}_{wallCell.y}",
                    1));
            }

            if (CurrentRun != null)
            {
                if (actorRepository != null)
                {
                    foreach (var enemy in actorRepository.Actors)
                    {
                        if (!enemy.IsAlive || enemy.Resonance <= 0 || !IsRunCellVisible(enemy.GridPosition)) continue;
                        for (int mark = 0; mark < enemy.Resonance; mark++)
                        {
                            var pip = viewFactory.CreateCell(markerRoot, enemy.GridPosition, null,
                                new Color(1f, .76f, .22f), "Resonance", 16, .1f);
                            pip.transform.position += new Vector3((mark - (enemy.Resonance - 1) * .5f) * .16f, -.42f);
                            markerViews.Add(pip);
                        }
                    }
                }

                foreach (var flame in CurrentRun.Flames)
                {
                    if (IsRunCellVisible(flame.Cell))
                        markerViews.Add(viewFactory.CreateCell(markerRoot, flame.Cell, null,
                            new Color(.1f, .91f, .86f, .42f), "SpiritFlame", 2, .86f));
                }
            }

            // 무기 View
            for (int i = 0; i < map.WeaponSpawns.Count; i++)
            {
                WeaponSpawnDefinition weaponSpawn = map.WeaponSpawns[i];
                if (weaponSpawn == null || !IsRunCellVisible(weaponSpawn.Position))
                {
                    continue;
                }

                var weaponMark = viewFactory.CreateCell(
                    markerRoot,
                    weaponSpawn.Position,
                    GetWeaponSprite(weaponSpawn.Weapon),
                    GetWeaponTint(weaponSpawn.Weapon),
                    $"Weapon_{i}",
                    4);
                weaponMark.transform.localScale = weaponSpawn.Weapon?.Frame != null
                    ? Vector3.one : new Vector3(2, 2, 1);
                markerViews.Add(weaponMark);
            }

            // 진열대 View
            for (int i = 0; i < map.ShopOffers.Count; i++)
            {
                ShopOfferDefinition shopOffer = map.ShopOffers[i];
                if (shopOffer == null || !IsRunCellVisible(shopOffer.Position))
                {
                    continue;
                }

                markerViews.Add(CreateShopShelfView(shopOffer, i));
            }

            DrawShopTeleportMarker(map.ShopEntrancePosition, "ShopEntranceMarker");
            DrawShopTeleportMarker(map.ShopExitPosition, "ShopExitMarker");

            // 출구 View
            if (map.FloorExitPosition != Vector2Int.zero && IsRunCellVisible(map.FloorExitPosition))
            {
                markerViews.Add(viewFactory.CreateCell(
                    markerRoot,
                    map.FloorExitPosition,
                    GetFloorExitSprite(),
                    GetFloorExitTint(),
                    "FloorExitMarker",
                    2));
            }
        }

        private void DrawShopTeleportMarker(Vector2Int position, string markerName)
        {
            if (!IsMarkerEnabled(position) || !IsRunCellVisible(position))
            {
                return;
            }

            GameObject marker = viewFactory.CreateCell(
                markerRoot,
                position,
                GetFloorExitSprite(),
                GetShopTeleportMarkerTint(),
                markerName,
                3);
            marker.transform.localScale = new Vector3(1.2f, 1.2f, 1f);
            markerViews.Add(marker);
        }

        private void DrawHubMarkers()
        {
            if (IsMarkerEnabled(CurrentMap.DungeonEntrancePosition))
            {
                markerViews.Add(viewFactory.CreateCell(
                    markerRoot,
                    CurrentMap.DungeonEntrancePosition,
                    GetDungeonEntranceSprite(),
                    GetDungeonEntranceTint(),
                    "DungeonEntrance",
                    2));
            }

        }

        private void RefreshHubPlayer()
        {
            activeActorIds.Clear();
            RefreshActorView(
                "HubPlayer",
                "HubPlayer",
                HubPlayerPosition,
                Vector2Int.zero,
                true,
                GetPlayerSprite(),
                GetPlayerTint(),
                GetPlayerIdleFrames(),
                GetPlayerIdleFrameRate(),
                20);
            Transform player = actorViews["HubPlayer"].transform;
            if (hubArt?.pavilion != null && player.Find("Player tile") == null)
            {
                player.localScale = Vector3.one;
                AddHubFootprint(player);
            }
            RemoveInactiveActorViews();
        }

        private void AddHubFootprint(Transform player)
        {
            // Keep the tile in world units even when the character sprite is scaled.
            var tile = new GameObject("Player tile").transform;
            tile.position = player.position;
            tile.SetParent(player, true);
            for (int i = 0; i < 4; i++)
            {
                var edge = viewFactory.CreateCell(tile, Vector2Int.zero, null,
                    new Color(.36f, 1, .85f, .92f), "Tile edge", 16).transform;
                bool vertical = i < 2;
                edge.localPosition = (vertical ? Vector3.right : Vector3.up) * (i % 2 == 0 ? -.51f : .51f);
                edge.localScale = vertical ? new Vector3(.045f, 1.06f, 1) : new Vector3(1.06f, .045f, 1);
            }
        }

        private void RefreshRunActors()
        {
            // 액터 View는 매번 전부 지우지 않고 ID 기준으로 재사용

            activeActorIds.Clear();
            IReadOnlyList<ActorEntity> actors = actorRepository.Actors;
            for (int i = 0; i < actors.Count; i++)
            {
                // 살아있는 액터 순회
                ActorEntity actor = actors[i];
                if (actor == null)
                {
                    continue;
                }

                bool playMoveCollision = actor.IsEnemy && actor.HasMoveCollisionFeedback;
                Vector2Int moveCollisionTargetCell = actor.MoveCollisionTargetCell;
                actor.HasMoveCollisionFeedback = false;

                if (!actor.IsAlive)
                {
                    continue;
                }

                if (actor.IsEnemy && !IsRunCellVisible(actor.GridPosition))
                {
                    continue;
                }

                Sprite sprite;
                Color tint;
                Sprite[] idleFrames;
                float idleFrameRate;
                int sortingOrder;
                if (actor.IsPlayer)
                {
                    sprite = GetPlayerSprite();
                    tint = GetPlayerTint();
                    idleFrames = GetPlayerIdleFrames();
                    idleFrameRate = GetPlayerIdleFrameRate();
                    sortingOrder = 20;
                }
                else
                {
                    sprite = GetEnemySprite(actor);
                    tint = GetEnemyTint(actor);
                    idleFrames = GetEnemyIdleFrames(actor);
                    idleFrameRate = GetEnemyIdleFrameRate(actor);
                    sortingOrder = 10;
                }

                // 액터 View 새로고침
                RefreshActorView(
                    actor.Id,
                    actor.DisplayName,
                    actor.GridPosition,
                    actor.FacingDirection,
                    actor.IsPlayer,
                    sprite,
                    tint,
                    idleFrames,
                    idleFrameRate,
                    sortingOrder);

                if (playMoveCollision &&
                    actorViews.TryGetValue(actor.Id, out ActorView actorView) &&
                    actorView != null)
                {
                    actorView.PlayMoveCollision(moveCollisionTargetCell);
                }
            }

            // 비활성화 액터 제거
            RemoveInactiveActorViews();
        }

        private void RefreshActorView(
            string actorId,
            string displayName,
            Vector2Int position,
            Vector2Int facingDirection,
            bool isPlayer,
            Sprite sprite,
            Color tint,
            Sprite[] idleFrames,
            float idleFrameRate,
            int sortingOrder)
        {
            if (string.IsNullOrEmpty(actorId))
            {
                return;
            }

            activeActorIds.Add(actorId);
            if (!actorViews.TryGetValue(actorId, out ActorView actorView) || actorView == null)
            {
                // 기존에 있는 액터는 재생성 X
                actorView = viewFactory.CreateActor(actorRoot, displayName, position, sprite, tint, sortingOrder);
                actorView.SetIdleAnimation(idleFrames, idleFrameRate);
                actorView.SetFacing(facingDirection);
                actorViews[actorId] = actorView;
                return;
            }

            actorView.name = displayName;
            actorView.SetIdleAnimation(idleFrames, idleFrameRate);
            actorView.SetVisual(sprite, tint, sortingOrder);
            actorView.SetFacing(facingDirection);
            actorView.MoveTo(position, isPlayer);
        }

        private void DrawEnemyPreparedTargetMarkers()
        {
            if (!ShowEnemyPreparedTargetMarkers)
            {
                return;
            }

            // 적 예고 View
            IReadOnlyList<ActorEntity> actors = actorRepository.Actors;
            for (int i = 0; i < actors.Count; i++)
            {
                ActorEntity actor = actors[i];
                if (actor == null ||
                    !actor.IsEnemy ||
                    !actor.IsAlive ||
                    !actor.HasPendingEnemyTargetCell ||
                    !IsRunCellVisible(actor.GridPosition))
                {
                    continue;
                }

                switch (actor.PendingEnemyAction)
                {
                    case EnemyActionType.Attack:
                        DrawEnemyPreparedAttackMarkers(actor);
                        break;
                    case EnemyActionType.BossSpaceCut:
                    case EnemyActionType.BossCloseAttack:
                    case EnemyActionType.BossCharge:
                        DrawBossPreparedMarkers(actor);
                        break;
                    case EnemyActionType.WanderMove:
                    case EnemyActionType.ChaseMove:
                        DrawEnemyPreparedMoveMarker(actor);
                        break;
                    default:
                        continue;
                }
            }
        }

        private void DrawEnemyPreparedAttackMarkers(ActorEntity actor)
        {
            EnemyAttackPatternDefinition attackPattern = actor.EnemyDefinition != null
                ? actor.EnemyDefinition.AttackPattern
                : null;

            if (attackPattern == null)
            {
                if (!IsRunCellVisible(actor.PendingEnemyTargetCell))
                {
                    return;
                }

                string fallbackMarkerName = $"Pending_{actor.PendingEnemyAction}_{actor.Id}";
                markerViews.Add(viewFactory.CreateCell(
                    markerRoot,
                    actor.PendingEnemyTargetCell,
                    GetEnemyAttackMarkerSprite(),
                    GetEnemyAttackMarkerTint(),
                    fallbackMarkerName,
                    6));
                return;
            }

            HashSet<Vector2Int> markedCells = new HashSet<Vector2Int>();
            for (int i = 0; i < attackPattern.Offsets.Count; i++)
            {
                Vector2Int offset = EnemyAttackPatternDefinition.RotateOffset(
                    attackPattern.Offsets[i],
                    actor.PendingEnemyFacingDirection);
                Vector2Int markerCell = actor.GridPosition + offset;
                if (!markedCells.Add(markerCell) || !IsRunCellVisible(markerCell))
                {
                    continue;
                }

                string markerName = $"Pending_{actor.PendingEnemyAction}_{actor.Id}_{markerCell.x}_{markerCell.y}";
                markerViews.Add(viewFactory.CreateCell(
                    markerRoot,
                    markerCell,
                    GetEnemyAttackMarkerSprite(),
                    GetEnemyAttackMarkerTint(),
                    markerName,
                    6));
            }
        }

        private void DrawEnemyPreparedMoveMarker(ActorEntity actor)
        {
            if (!IsRunCellVisible(actor.PendingEnemyTargetCell))
            {
                return;
            }

            string markerName = $"Pending_{actor.PendingEnemyAction}_{actor.Id}";
            markerViews.Add(viewFactory.CreateCell(
                markerRoot,
                actor.PendingEnemyTargetCell,
                GetEnemyMoveMarkerSprite(),
                GetEnemyMoveMarkerTint(),
                markerName,
                6));
        }

        private void UpdateRunFog()
        {
            visibleCells.Clear();
            if (CurrentRun?.Player == null || CurrentMap == null)
            {
                return;
            }

            if (CurrentRun.BossRoomEntered)
            {
                for (int i = 0; i < CurrentMap.WalkableCells.Count; i++)
                {
                    Vector2Int cell = CurrentMap.WalkableCells[i];
                    visibleCells.Add(cell);
                    exploredCells.Add(cell);
                }

                return;
            }

            Vector2Int playerCell = CurrentRun.Player.GridPosition;
            for (int i = 0; i < CurrentMap.WalkableCells.Count; i++)
            {
                Vector2Int cell = CurrentMap.WalkableCells[i];
                int distance = Mathf.Abs(cell.x - playerCell.x) + Mathf.Abs(cell.y - playerCell.y);
                if (distance > RunVisionRange)
                {
                    continue;
                }

                visibleCells.Add(cell);
                exploredCells.Add(cell);
            }
        }

        private void DrawRunFog(MapDefinition map)
        {
            if (CurrentRun == null || map == null)
            {
                return;
            }

            EnsureFogViews(map);
            for (int i = 0; i < map.WalkableCells.Count; i++)
            {
                Vector2Int cell = map.WalkableCells[i];
                if (!fogRenderers.TryGetValue(cell, out SpriteRenderer fogRenderer) || fogRenderer == null)
                {
                    continue;
                }

                if (visibleCells.Contains(cell))
                {
                    fogRenderer.gameObject.SetActive(false);
                    continue;
                }

                bool explored = exploredCells.Contains(cell);
                fogRenderer.gameObject.SetActive(true);
                fogRenderer.color = explored ? GetExploredFogTint() : GetUnexploredFogTint();
                fogRenderer.sortingOrder = explored ? ExploredFogSortingOrder : UnexploredFogSortingOrder;
            }
        }

        private void EnsureFogViews(MapDefinition map)
        {
            if (renderedFogMap == map)
            {
                return;
            }

            ClearFogViews();
            if (fogRoot == null)
            {
                BuildWorldRoots();
            }

            for (int i = 0; i < map.WalkableCells.Count; i++)
            {
                Vector2Int cell = map.WalkableCells[i];
                GameObject fog = viewFactory.CreateCell(
                    fogRoot,
                    cell,
                    null,
                    GetUnexploredFogTint(),
                    $"Fog_{cell.x}_{cell.y}",
                    UnexploredFogSortingOrder);
                fog.transform.localScale = new Vector3(1f, 1f, 1f);
                fogViews.Add(fog);

                SpriteRenderer renderer = fog.GetComponent<SpriteRenderer>();
                if (renderer != null)
                {
                    fogRenderers[cell] = renderer;
                }
            }

            renderedFogMap = map;
        }

        private void EnsureCamera()
        {
            mainCamera = Camera.main;
            bool createdCamera = false;
            if (mainCamera == null)
            {
                GameObject cameraObject = new GameObject("Main Camera");
                cameraObject.tag = "MainCamera";
                mainCamera = cameraObject.AddComponent<Camera>();
                cameraObject.AddComponent<AudioListener>();
                createdCamera = true;
            }

            mainCamera.orthographic = true;
            mainCamera.orthographicSize = 10f;
            mainCamera.backgroundColor = new Color(0.03f, 0.02f, 0.03f);
            if (createdCamera)
            {
                mainCamera.transform.position = new Vector3(0f, 0f, CameraZ);
            }
            else if (!Mathf.Approximately(mainCamera.transform.position.z, CameraZ))
            {
                Vector3 position = mainCamera.transform.position;
                position.z = CameraZ;
                mainCamera.transform.position = position;
            }
        }

        private void BuildWorldRoots()
        {
            worldRoot = new GameObject("ProductionWorld").transform;
            floorRoot = new GameObject("Floor").transform;
            floorRoot.SetParent(worldRoot, false);
            actorRoot = new GameObject("Actors").transform;
            actorRoot.SetParent(worldRoot, false);
            markerRoot = new GameObject("Markers").transform;
            markerRoot.SetParent(worldRoot, false);
            fogRoot = new GameObject("Fog").transform;
            fogRoot.SetParent(worldRoot, false);
        }

        private void FollowRunPlayer()
        {
            if (CurrentRun?.Player == null)
            {
                SetCameraFollowTarget(null, CurrentMap != null ? CurrentMap.PlayerSpawn : Vector2Int.zero);
                return;
            }

            SetCameraFollowTargetByActorId(CurrentRun.Player.Id, CurrentRun.Player.GridPosition);
        }

        private void FollowHubPlayer()
        {
            SetCameraFollowTargetByActorId("HubPlayer", HubPlayerPosition);
        }

        private void SetCameraFollowTargetByActorId(string actorId, Vector2Int fallbackCell)
        {
            if (!string.IsNullOrEmpty(actorId) &&
                actorViews.TryGetValue(actorId, out ActorView actorView) &&
                actorView != null)
            {
                SetCameraFollowTarget(actorView.transform, fallbackCell);
                return;
            }

            SetCameraFollowTarget(null, fallbackCell);
        }

        private void SetCameraFollowTarget(Transform target, Vector2Int fallbackCell)
        {
            cameraFollowTarget = target;
            if (cameraFollowTarget == null)
            {
                MoveCameraTo(new Vector3(fallbackCell.x, fallbackCell.y, CameraZ));
            }
        }

        private void LateUpdate()
        {
            if (cameraFollowTarget == null)
            {
                return;
            }

            Vector3 targetPosition = cameraFollowTarget.position;
            if (CurrentRun == null && hubArt?.pavilion != null)
            {
                float aspect = mainCamera.aspect;
                // Scale one source pixel to a whole number of screen pixels on portrait displays.
                int zoom = Mathf.Max(1, Mathf.RoundToInt(mainCamera.pixelWidth / (11f * 16)));
                float halfHeight = Mathf.Min(13f, 9.5f / aspect, mainCamera.pixelHeight / (32f * zoom));
                float halfWidth = halfHeight * aspect;
                mainCamera.orthographicSize = halfHeight;
                var center = new Vector3(targetPosition.x, targetPosition.y + 1.25f, CameraZ);
                if (!snapHubCamera)
                    center = Vector3.SmoothDamp(lastCameraBasePosition, center, ref hubVelocity, .13f);
                snapHubCamera = false;
                center.x = Mathf.Clamp(center.x, hubBounds.min.x + halfWidth, hubBounds.max.x - halfWidth);
                center.y = Mathf.Clamp(center.y, hubBounds.min.y + halfHeight, hubBounds.max.y - halfHeight);
                MoveCameraTo(center);
                // Snap only the render position so rounding cannot stall SmoothDamp.
                mainCamera.transform.position = new Vector3(Mathf.Round(center.x * 16) / 16,
                    Mathf.Round(center.y * 16) / 16, CameraZ);
                return;
            }
            MoveCameraTo(new Vector3(targetPosition.x, targetPosition.y, CameraZ));
        }

        private void MoveCameraTo(Vector3 position)
        {
            if (mainCamera == null)
            {
                EnsureCamera();
            }

            lastCameraBasePosition = position;
            if (mainCamera != null)
            {
                mainCamera.transform.position = position + cameraShakeOffset;
            }
        }

        private GameObject CreateShopShelfView(ShopOfferDefinition shopOffer, int index)
        {
            if (shopShelfViewPrefab == null)
            {
                return viewFactory.CreateCell(
                    markerRoot,
                    shopOffer.Position,
                    GetWeaponSprite(shopOffer.Weapon),
                    GetShopOfferTint(shopOffer.Weapon),
                    $"ShopOffer_{index}",
                    5);
            }

            GameObject shelfView = Instantiate(shopShelfViewPrefab, markerRoot);
            shelfView.name = $"ShopOffer_{index}";
            shelfView.transform.position = new Vector3(shopOffer.Position.x, shopOffer.Position.y, 0f);

            Transform shelfTransform = shelfView.transform.Find("ShelfRenderer");
            SpriteRenderer shelfRenderer = shelfTransform != null
                ? shelfTransform.GetComponent<SpriteRenderer>()
                : null;
            if (shelfRenderer != null)
            {
                shelfRenderer.sortingOrder = 4;
            }

            Transform itemTransform = shelfView.transform.Find("ItemIconRenderer");
            SpriteRenderer itemRenderer = itemTransform != null
                ? itemTransform.GetComponent<SpriteRenderer>()
                : null;
            if (itemRenderer != null)
            {
                itemRenderer.sprite = GetWeaponSprite(shopOffer.Weapon);
                itemRenderer.color = GetShopOfferTint(shopOffer.Weapon);
                itemRenderer.sortingOrder = 5;
            }

            Transform popupAnchor = shelfView.transform.Find("PopupAnchor");
            shopPopupAnchors[shopOffer.Position] = popupAnchor != null
                ? popupAnchor
                : shelfView.transform;

            return shelfView;
        }

        private void DrawBossPreparedMarkers(ActorEntity actor)
        {
            HashSet<Vector2Int> markedCells = new HashSet<Vector2Int>();
            for (int i = 0; i < actor.PendingBossAffectedCells.Count; i++)
            {
                Vector2Int markerCell = actor.PendingBossAffectedCells[i];
                if (!markedCells.Add(markerCell) || !IsRunCellVisible(markerCell))
                {
                    continue;
                }

                string markerName = $"Pending_{actor.PendingEnemyAction}_{actor.Id}_{markerCell.x}_{markerCell.y}";
                markerViews.Add(viewFactory.CreateCell(
                    markerRoot,
                    markerCell,
                    GetEnemyAttackMarkerSprite(),
                    GetEnemyAttackMarkerTint(),
                    markerName,
                    6));
            }
        }

        private void PlayDamageScreenShake()
        {
            if (!GameSettingsService.ScreenShakeEnabled ||
                mainCamera == null ||
                GetEnemyDamageScreenShakeDuration() <= 0f ||
                GetEnemyDamageScreenShakeMagnitude() <= 0f)
            {
                return;
            }

            if (screenShakeRoutine != null)
            {
                StopCoroutine(screenShakeRoutine);
            }

            screenShakeRoutine = StartCoroutine(ShakeCamera(
                GetEnemyDamageScreenShakeDuration(),
                GetEnemyDamageScreenShakeMagnitude()));
        }

        private IEnumerator ShakeCamera(float duration, float magnitude)
        {
            float elapsed = 0f;
            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / duration);
                float strength = Mathf.Lerp(magnitude, 0f, t);
                Vector2 offset = Random.insideUnitCircle * strength;
                cameraShakeOffset = new Vector3(offset.x, offset.y, 0f);
                MoveCameraTo(lastCameraBasePosition);
                yield return null;
            }

            cameraShakeOffset = Vector3.zero;
            MoveCameraTo(lastCameraBasePosition);
            screenShakeRoutine = null;
        }

        private void MarkFloorDirtyIfMapChanged(MapDefinition mapDefinition)
        {
            if (renderedFloorMap != mapDefinition)
            {
                renderedFloorMap = null;
            }
        }

        private void ClearAllViews()
        {
            ClearFloorViews();
            ClearMarkerViews();
            ClearFogViews();
            ClearActorViews();
            ClearRunFogState();
            renderedFloorMap = null;
        }

        private void ClearFloorViews()
        {
            DestroyViews(floorViews);
        }

        private void ClearMarkerViews()
        {
            shopPopupAnchors.Clear();
            DestroyViews(markerViews);
        }

        private void ClearFogViews()
        {
            DestroyViews(fogViews);
            fogRenderers.Clear();
            renderedFogMap = null;
        }

        private void ClearActorViews()
        {
            foreach (ActorView actorView in actorViews.Values)
            {
                if (actorView != null)
                {
                    Destroy(actorView.gameObject);
                }
            }

            actorViews.Clear();
            activeActorIds.Clear();
        }

        private void RemoveInactiveActorViews()
        {
            List<string> removedActorIds = null;
            foreach (KeyValuePair<string, ActorView> entry in actorViews)
            {
                if (activeActorIds.Contains(entry.Key))
                {
                    continue;
                }

                if (entry.Value != null)
                {
                    Destroy(entry.Value.gameObject);
                }

                if (removedActorIds == null)
                {
                    removedActorIds = new List<string>();
                }

                removedActorIds.Add(entry.Key);
            }

            if (removedActorIds == null)
            {
                return;
            }

            for (int i = 0; i < removedActorIds.Count; i++)
            {
                actorViews.Remove(removedActorIds[i]);
            }
        }

        private void DestroyViews(List<GameObject> views)
        {
            for (int i = 0; i < views.Count; i++)
            {
                if (views[i] != null)
                {
                    Destroy(views[i]);
                }
            }

            views.Clear();
        }

        private static bool IsMarkerEnabled(Vector2Int position)
        {
            return position != Vector2Int.zero;
        }

        private void ClearRunFogState()
        {
            exploredCells.Clear();
            visibleCells.Clear();
        }

        private bool IsRunCellVisible(Vector2Int cell)
        {
            return CurrentRun == null || visibleCells.Contains(cell);
        }

        private Sprite GetFloorSprite(Vector2Int cell, int floor)
        {
            if (visualSet == null) return null;
            if (visualSet.FloorVariantSprite == null) return visualSet.FloorSprite;

            // Mix coordinates independently of draw order and gameplay RNG.
            unchecked
            {
                uint hash = (uint)floor * 0x9e3779b9u + (uint)cell.x * 73856093u + (uint)cell.y * 19349663u;
                hash ^= hash >> 16;
                hash *= 0x85ebca6bu;
                hash ^= hash >> 13;
                hash *= 0xc2b2ae35u;
                hash ^= hash >> 16;
                return (hash >> 8) < visualSet.FloorVariantChance * 16777216f
                    ? visualSet.FloorVariantSprite
                    : visualSet.FloorSprite;
            }
        }

        private Color GetFloorTint()
        {
            return visualSet != null ? visualSet.FloorTint : new Color(0.16f, 0.13f, 0.14f);
        }

        private Sprite GetWallSprite()
        {
            return visualSet != null ? visualSet.WallSprite : null;
        }

        private Color GetWallTint()
        {
            return visualSet != null ? visualSet.WallTint : new Color(0.08f, 0.08f, 0.09f);
        }

        private Sprite GetPlayerSprite()
        {
            return visualSet != null ? visualSet.PlayerSprite : null;
        }

        private Color GetPlayerTint()
        {
            return visualSet != null ? visualSet.PlayerTint : new Color(0.91f, 0.86f, 0.78f);
        }

        private Sprite[] GetPlayerIdleFrames()
        {
            return visualSet != null ? visualSet.PlayerIdleFrames : null;
        }

        private float GetPlayerIdleFrameRate()
        {
            return visualSet != null ? visualSet.PlayerIdleFrameRate : 8f;
        }

        private Sprite GetEnemySprite(ActorEntity actor)
        {
            if (actor?.EnemyDefinition != null && actor.EnemyDefinition.Sprite != null)
            {
                return actor.EnemyDefinition.Sprite;
            }

            return visualSet != null ? visualSet.DefaultEnemySprite : null;
        }

        private Color GetEnemyTint(ActorEntity actor)
        {
            if (actor?.EnemyDefinition != null && actor.EnemyDefinition.Sprite != null)
            {
                return actor.EnemyDefinition.Tint;
            }

            return visualSet != null ? visualSet.DefaultEnemyTint : new Color(0.63f, 0.25f, 0.21f);
        }

        private static Sprite[] GetEnemyIdleFrames(ActorEntity actor)
        {
            return actor?.EnemyDefinition != null
                ? actor.EnemyDefinition.IdleFrames
                : null;
        }

        private static float GetEnemyIdleFrameRate(ActorEntity actor)
        {
            return actor?.EnemyDefinition != null
                ? actor.EnemyDefinition.IdleFrameRate
                : 8f;
        }

        private Sprite GetWeaponSprite(WeaponDefinition weapon)
        {
            if (weapon != null && weapon.Sprite != null)
            {
                return weapon.Sprite;
            }

            return visualSet != null ? visualSet.DefaultWeaponSprite : null;
        }

        private Color GetWeaponTint(WeaponDefinition weapon)
        {
            if (weapon != null)
            {
                return weapon.Tint;
            }

            return visualSet != null ? visualSet.DefaultWeaponTint : new Color(0.75f, 0.43f, 0.18f);
        }

        private Color GetShopOfferTint(WeaponDefinition weapon)
        {
            Color tint = GetWeaponTint(weapon);
            return Color.Lerp(tint, new Color(1f, 0.82f, 0.22f), 0.35f);
        }

        private Sprite GetFloorExitSprite()
        {
            return visualSet != null ? visualSet.FloorExitSprite : null;
        }

        private Color GetFloorExitTint()
        {
            return visualSet != null ? visualSet.FloorExitTint : new Color(0.76f, 0.65f, 0.17f);
        }

        private Color GetShopTeleportMarkerTint()
        {
            return new Color(0.25f, 0.82f, 0.85f);
        }

        private Sprite GetDungeonEntranceSprite()
        {
            return visualSet != null ? visualSet.DungeonEntranceSprite : null;
        }

        private Color GetDungeonEntranceTint()
        {
            return visualSet != null ? visualSet.DungeonEntranceTint : new Color(0.62f, 0.29f, 0.22f);
        }

        private Sprite GetEnemyAttackMarkerSprite()
        {
            return visualSet != null ? visualSet.EnemyAttackMarkerSprite : null;
        }

        private Color GetEnemyAttackMarkerTint()
        {
            return visualSet != null ? visualSet.EnemyAttackMarkerTint : new Color(0.82f, 0.16f, 0.13f);
        }

        private Sprite GetEnemyMoveMarkerSprite()
        {
            return visualSet != null ? visualSet.EnemyMoveMarkerSprite : null;
        }

        private Color GetEnemyMoveMarkerTint()
        {
            return visualSet != null ? visualSet.EnemyMoveMarkerTint : new Color(0.18f, 0.68f, 0.26f);
        }

        private Sprite[] GetEnemyDamageEffectFrames()
        {
            return visualSet != null ? visualSet.EnemyDamageEffectFrames : null;
        }

        private Color GetEnemyDamageEffectTint()
        {
            return visualSet != null ? visualSet.EnemyDamageEffectTint : Color.white;
        }

        private float GetEnemyDamageEffectFrameRate()
        {
            return visualSet != null ? visualSet.EnemyDamageEffectFrameRate : 18f;
        }

        private float GetEnemyDamageEffectScale()
        {
            return visualSet != null ? visualSet.EnemyDamageEffectScale : 1f;
        }

        private float GetEnemyDamageScreenShakeDuration()
        {
            return visualSet != null ? visualSet.EnemyDamageScreenShakeDuration : 0.12f;
        }

        private float GetEnemyDamageScreenShakeMagnitude()
        {
            return visualSet != null ? visualSet.EnemyDamageScreenShakeMagnitude : 0.12f;
        }

        private Color GetUnexploredFogTint()
        {
            return visualSet != null ? visualSet.UnexploredFogTint : Color.black;
        }

        private Color GetExploredFogTint()
        {
            return visualSet != null ? visualSet.ExploredFogTint : new Color(0.45f, 0.45f, 0.45f, 0.65f);
        }
    }
}
