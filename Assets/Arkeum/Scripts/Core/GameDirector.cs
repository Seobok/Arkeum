using System.Collections.Generic;
using Arkeum.Production.Gameplay.Actors;
using Arkeum.Production.Gameplay.Interaction;
using Arkeum.Production.Gameplay.Map;
using Arkeum.Production.Gameplay.Progression;
using Arkeum.Production.Gameplay.Run;
using Arkeum.Production.Gameplay.Timing;
using Arkeum.Production.Presentation.Audio;
using Arkeum.Production.Infrastructure.Persistence;
using UnityEngine;

namespace Arkeum.Production.Core
{
    public sealed class GameDirector : MonoBehaviour
    {
        private const int PlayerMaxHP = 12;
        private const int StartingRunFloor = 1;

        [SerializeField] private GameState startingState = GameState.Hub;

        private readonly List<string> lostResultLines = new List<string>();
        private readonly List<string> keptResultLines = new List<string>();

        private Vector2Int hubPlayerPosition;

        public GameState CurrentState { get; private set; }
        public ServiceRegistry Services { get; private set; }
        public RunController CurrentRunController { get; private set; }
        public SaveProfile ActiveProfile { get; private set; }

        private void Update()
        {
            if (Services == null)
            {
                return;
            }

            // 현재 게임의 상태에 따라 인풋을 변경
            switch (CurrentState)
            {
                case GameState.Hub:
                    UpdateHubInput();
                    break;
                case GameState.InRun:
                    UpdateRunInput();
                    break;
                case GameState.TimingChallenge:
                    UpdateTimingChallengeInput();
                    break;
                case GameState.RunResult:
                    UpdateRunResultInput();
                    break;
            }
        }

        public void Initialize(ServiceRegistry services, SaveProfile profile, SaveGameData loadedGame = null)
        {
            Services = services;
            ActiveProfile = profile;

            if (loadedGame != null)
            {
                if (loadedGame.Run != null && RestoreRun(loadedGame.Run))
                {
                    return;
                }

                CurrentState = GameState.Hub;
                EnterHub("Save loaded. The return altar receives you once more.");
                return;
            }

            CurrentState = startingState;

            switch(startingState)
            {
                case GameState.Hub:
                    EnterHub("The return altar receives you once more.");
                    break;
                case GameState.InRun:
                    StartRun();
                    break;
                case GameState.RunResult: 
                    break;
            }
        }

        // 허브 진입시 호출 (초기화)
        public void EnterHub(string message = null)
        {
            //맵 생성 및 인터렉션 연결
            Services.MapService.LoadHubMap();
            ApplySceneInteractablePositions();
            hubPlayerPosition = Services.MapService.CurrentMap.PlayerSpawn;
            BuildHubInteractables();

            //씬 배치
            Services.WorldPresenter.BindHub(Services.MapService.CurrentMap, hubPlayerPosition);
            Services.WorldPresenter.SetActorRepository(null);
            Services.WorldPresenter.Refresh();

            //타이밍 팝업 제거
            Services.TimingPopupPresenter.Hide();
            Services.TimingService.CancelCurrent();

            //HUD 허브에 맞게 재설정
            Services.HudPresenter.BindRun(null);
            Services.HudPresenter.ClearRunResult();
            Services.HudPresenter.SetDialogue(string.Empty);
            Services.HudPresenter.SetMessage(message ?? "The embers of the return altar flicker quietly.");
            Services.ResultScreenPresenter.Hide();

            CurrentRunController = null;
            CurrentState = GameState.Hub;
            
            Services.AudioCueService.PlayHubBgm();
        }

        // 런 시작시 호출 (초기화)
        public void StartRun()
        {
            // 맵 생성, 액터 생성 및 인터렉션 연결
            int runFloor = StartingRunFloor;
            RunFloorDefinition floorDefinition = Services.MapService.GetRunFloor(runFloor);
            Services.MapService.LoadRunFloor(floorDefinition, runFloor);
            ApplySceneInteractablePositions();
            BuildRunActors();
            BuildRunInteractables();

            // 런 컨트롤러 생성
            RunController runController = new RunController(
                Services.TurnSystem,
                Services.CombatSystem,
                Services.EnemyTurnSystem,
                Services.InteractionSystem,
                Services.MapService,
                Services.ActorRepository,
                Services.TimingService,
                ActiveProfile);

            // 런 스테이트 생성
            RunState runState = runController.CreateRunState(ActiveProfile, Services.RunDefinition?.StartingLoadout);
            runState.CurrentFloor = runFloor;
            runState.CurrentFloorDefinition = floorDefinition;
            // 플레이어 설정
            ActorEntity player = Services.ActorRepository.Player;
            //TODO :: 추후에는 다른 파일에서 값을 읽어올 수 있도록, 데이터를 관리하는 파일을 생성해야 함.
            player.SetMaxHp(PlayerMaxHP);
            player.SetCurrentHp(PlayerMaxHP);
            runState.Player = player;
            
            // 런 컨트롤러에 런 스테이트 주입
            runController.Begin(runState);
            CurrentRunController = runController;

            //씬 오브젝트 및 HUD 초기화
            CurrentState = GameState.RunPreparing;
            Services.WorldPresenter.SetActorRepository(Services.ActorRepository);
            Services.WorldPresenter.BindRun(runState, Services.MapService.CurrentMap);
            Services.WorldPresenter.Refresh();
            Services.HudPresenter.BindRun(runState);
            Services.HudPresenter.SetDialogue(string.Empty);
            Services.HudPresenter.SetMessage("You descend into the ash corridor. Enemies react after every action.");
            Services.ResultScreenPresenter.Hide();
            CurrentState = GameState.InRun;
            
            Services.AudioCueService.PlayRunBgm();
        }

        // 런 결과 출력
        public void ShowRunResult()
        {
            if (CurrentRunController?.CurrentRun == null)
            {
                return;
            }

            // 클리어 데이터 처리
            Services.ProgressionService.ApplyRunEnd(ActiveProfile, CurrentRunController.CurrentRun);

            // 클리어 UI 데이터 입력
            Services.ProgressionService.BuildResultLines(
                ActiveProfile,
                CurrentRunController.CurrentRun,
                lostResultLines,
                keptResultLines);

            // 클리어 UI
            Services.HudPresenter.SetRunResult(lostResultLines, keptResultLines);
            Services.HudPresenter.SetMessage(CurrentRunController.CurrentRun.EndReason == RunEndReason.Death
                ? "Death is not the end, only the start of reckoning."
                : "The recovered light returns to the altar.");
            Services.ResultScreenPresenter.Show(CurrentRunController.CurrentRun, ActiveProfile);
            Services.AudioCueService.PlayRunResult(CurrentRunController.CurrentRun.EndReason);

            Services.WorldPresenter.Refresh();
            CurrentState = GameState.RunResult;
        }

        // HUB 인풋
        private void UpdateHubInput()
        {
            if (Services.HudPresenter.IsMapOpen || Time.timeScale == 0)
            {
                Services.InputReader.TryGetMoveDirection(out _);
                return;
            }

            // 방향키 입력 확인
            if (!Services.InputReader.TryGetMoveDirection(out Vector2Int direction))
            {
                return;
            }

            Vector2Int target = hubPlayerPosition + direction;

            // 인터렉션
            if (Services.InteractionSystem.TryInteract(target, Services.ActorRepository.Player))
            {
                Services.WorldPresenter.UpdateHubPlayerPosition(hubPlayerPosition);
                Services.WorldPresenter.Refresh();
                return;
            }

            // 이동 가능한 위치인지
            if (!Services.MapService.IsWalkableCell(target))
            {
                Services.HudPresenter.SetMessage("The path is blocked.");
                Services.AudioCueService.PlayActionDenied();
                return;
            }

            // 이동
            hubPlayerPosition = target;
            Services.WorldPresenter.UpdateHubPlayerPosition(hubPlayerPosition);
            Services.WorldPresenter.Refresh();
            Services.AudioCueService.PlayPlayerMove();
            UpdateHubLocationMessage();
        }

        // RUN 인풋
        private void UpdateRunInput()
        {
            if (CurrentRunController == null)
            {
                return;
            }

            // 타이밍 토글 ( 턴 소모 X )
            if (Services.InputReader.WasTimingTogglePressed())
            {
                CurrentRunController.ToggleTimingMode();
                Services.HudPresenter.SetMessage(CurrentRunController.LastMessage);
                return;
            }

            PlayerActionResultType actionResult = PlayerActionResultType.NotHandled;
            int playerHpBeforeAction = GetCurrentRunPlayerHp();

            // 방향키 입력 확인
            if (Services.InputReader.TryGetMoveDirection(out Vector2Int direction))
            {
                actionResult = CurrentRunController.TryHandlePlayerAction(direction);
            }

            if (actionResult == PlayerActionResultType.NotHandled)
            {
                return;
            }

            // 타이밍 공격
            if (actionResult == PlayerActionResultType.TimingChallengeStarted)
            {
                TimingSession session = Services.TimingService.CurrentSession;
                Services.WorldPresenter.Refresh();
                Services.TimingPopupPresenter.Show(session);
                if (session != null && session.HasStarted)
                {
                    Services.AudioCueService.PlayTimingStart();
                }

                Services.HudPresenter.SetMessage(CurrentRunController.LastMessage);
                CurrentState = GameState.TimingChallenge;
                return;
            }

            CompleteHandledRunAction(playerHpBeforeAction);
        }

        private void UpdateTimingChallengeInput()
        {
            TimingSession session = Services.TimingService.CurrentSession;
            if (session == null)
            {
                Services.TimingPopupPresenter.Hide();
                CurrentState = GameState.InRun;
                return;
            }

            if (!session.HasStarted)
            {
                // 준비 시간 동안 발생한 키보드 및 모바일 입력은 다음 프레임으로 넘기지 않는다.
                Services.InputReader.WasTimingActionPressed();
                if (session.TickStartDelay(Time.deltaTime))
                {
                    Services.AudioCueService.PlayTimingStart();
                }

                return;
            }

            Services.TimingService.Tick(Time.deltaTime);
            ITimingChallengeRuntime runtime = session.Runtime;
            if (Services.InputReader.WasTimingActionPressed())
            {
                CompleteTimingChallenge(session, runtime.EvaluateAction());
                return;
            }

            if (runtime.IsExpired)
            {
                CompleteTimingChallenge(session, runtime.EvaluateTimeout());
            }
        }

        private void CompleteTimingChallenge(TimingSession session, TimingResultGrade grade)
        {
            Services.AudioCueService.PlayTimingResult(grade);
            TimingAttackResult result = session.BuildResult(grade);
            int playerHpBeforeAction = GetCurrentRunPlayerHp();
            CurrentRunController.ResolveTimedAttack(result);
            Services.TimingPopupPresenter.Hide();
            CurrentState = GameState.InRun;
            CompleteHandledRunAction(playerHpBeforeAction);
        }

        //플레이어의 행동이 끝나고 난 후 처리
        private void CompleteHandledRunAction(int playerHpBeforeAction)
        {
            //효과음 및 사운드
            Services.AudioCueService.PlayRunActionFeedback(CurrentRunController.LastActionFeedback);
            bool playerDamaged = DidCurrentRunPlayerHpDecrease(playerHpBeforeAction);
            if (playerDamaged)
            {
                Services.AudioCueService.PlayPlayerHit();
            }

            //이펙트
            Services.WorldPresenter.Refresh();
            Services.WorldPresenter.PlayEnemyDamageEffects(CurrentRunController.DamagedEnemyCells, CurrentRunController.DoubleSlashCell);
            if (playerDamaged)
            {
                Services.WorldPresenter.PlayPlayerDamageFeedback();
            }

            Services.HudPresenter.SetMessage(CurrentRunController.LastMessage);

            //만약 런이 끝났다면 결과 호출 / 다음 층 진행
            if (CurrentRunController.CurrentRun.EndReason != RunEndReason.None)
            {
                if (CurrentRunController.CurrentRun.EndReason == RunEndReason.FloorClear && TryAdvanceToNextFloor())
                {
                    return;
                }

                ShowRunResult();
            }
        }

        // 추후 저장 슬롯 버튼의 OnClick(int)에 1, 2, 3을 전달하면 된다.
        public void SaveToSlot(int slotNumber)
        {
            if (!TrySaveToSlot(slotNumber, out string error))
            {
                Debug.LogWarning($"[GameDirector] Could not save slot {slotNumber}: {error}", this);
                Services?.HudPresenter?.SetMessage($"Save failed: {error}");
                return;
            }

            Services.HudPresenter.SetMessage($"Game saved to slot {slotNumber}.");
        }

        public bool TrySaveToSlot(int slotNumber, out string error)
        {
            if (Services?.SaveGameService == null)
            {
                error = "Save service is not initialized.";
                return false;
            }

            if (CurrentState != GameState.Hub && CurrentState != GameState.InRun)
            {
                error = "Saving is only available in the hub or during a run between actions.";
                return false;
            }

            RunState runState = CurrentRunController?.CurrentRun;
            MapDefinition map = runState != null ? Services.MapService.CurrentMap : null;
            IReadOnlyList<ActorEntity> actors = runState != null ? Services.ActorRepository.Actors : null;
            return Services.SaveGameService.TrySave(
                slotNumber,
                CurrentState,
                ActiveProfile,
                runState,
                map,
                actors,
                out error);
        }

        public void LoadFromSlot(int slotNumber)
        {
            if (Services?.SaveGameService == null)
            {
                Debug.LogWarning("[GameDirector] Save service is not initialized.", this);
                return;
            }

            if (!Services.SaveGameService.TryLoad(slotNumber, out SaveGameData data, out string error))
            {
                Debug.LogWarning($"[GameDirector] Could not load slot {slotNumber}: {error}", this);
                return;
            }

            ActiveProfile = data.Profile ?? new SaveProfile();
            if (data.Run != null && RestoreRun(data.Run))
            {
                return;
            }

            EnterHub($"Save slot {slotNumber} loaded.");
        }

        private bool RestoreRun(RunSaveData savedRun)
        {
            if (Services?.SaveGameService == null || savedRun?.Map == null)
            {
                return false;
            }

            RunFloorDefinition floorDefinition = Services.MapService.GetRunFloor(savedRun.CurrentFloor);
            MapDefinition map = Services.SaveGameService.RestoreMap(savedRun.Map);
            if (map == null)
            {
                return false;
            }

            Services.MapService.RestoreRunMap(map, floorDefinition);
            List<ActorEntity> actors = Services.SaveGameService.RestoreActors(savedRun.Actors);
            Services.ActorRepository.SetActors(actors);
            ActorEntity player = Services.ActorRepository.Player;
            if (player == null)
            {
                Debug.LogError("[GameDirector] The save file does not contain a player actor.", this);
                return false;
            }

            RunState runState = Services.SaveGameService.RestoreRunState(savedRun, floorDefinition, player);
            RunController runController = new RunController(
                Services.TurnSystem,
                Services.CombatSystem,
                Services.EnemyTurnSystem,
                Services.InteractionSystem,
                Services.MapService,
                Services.ActorRepository,
                Services.TimingService,
                ActiveProfile);
            runController.Begin(runState);
            CurrentRunController = runController;
            BuildRunInteractables();

            Services.TimingPopupPresenter.Hide();
            Services.TimingService.CancelCurrent();
            Services.WorldPresenter.SetActorRepository(Services.ActorRepository);
            Services.WorldPresenter.BindRun(runState, map);
            Services.WorldPresenter.Refresh();
            Services.HudPresenter.BindRun(runState);
            Services.HudPresenter.ClearRunResult();
            Services.HudPresenter.SetDialogue(string.Empty);
            Services.HudPresenter.SetMessage($"Save loaded: floor {runState.CurrentFloor}.");
            Services.ResultScreenPresenter.Hide();
            CurrentState = GameState.InRun;
            Services.AudioCueService.PlayRunBgm();
            return true;
        }

        private int GetCurrentRunPlayerHp()
        {
            return CurrentRunController?.CurrentRun?.Player != null
                ? CurrentRunController.CurrentRun.Player.CurrentHp
                : 0;
        }

        private bool DidCurrentRunPlayerHpDecrease(int previousHp)
        {
            return CurrentRunController?.CurrentRun?.Player != null &&
                CurrentRunController.CurrentRun.Player.CurrentHp < previousHp;
        }

        // 다음 층으로 이동
        private bool TryAdvanceToNextFloor()
        {
            RunState runState = CurrentRunController?.CurrentRun;
            if (runState == null)
            {
                return false;
            }

            int nextFloor = runState.CurrentFloor + 1;
            RunFloorDefinition nextFloorDefinition = Services.MapService.GetRunFloor(nextFloor);
            if (nextFloorDefinition == null)
            {
                return false;
            }

            int currentHp = runState.Player != null ? runState.Player.CurrentHp : PlayerMaxHP;
            Services.MapService.LoadRunFloor(nextFloorDefinition, nextFloor);
            if (Services.MapService.CurrentMap == null)
            {
                Debug.LogError($"[GameDirector] Failed to advance to floor {nextFloor}. Run floor map was not created.");
                return false;
            }

            ApplySceneInteractablePositions();
            BuildRunActors(runState.Player);
            BuildRunInteractables();

            ActorEntity player = Services.ActorRepository.Player;
            if (player == null)
            {
                Debug.LogError($"[GameDirector] Failed to advance to floor {nextFloor}. Player actor was not created.");
                return false;
            }

            runState.CurrentFloor = nextFloor;
            runState.Flames.Clear();
            runState.MovedLastTurn = false;
            runState.CurrentFloorDefinition = nextFloorDefinition;
            runState.FloorExitUsed = false;
            runState.BossRoomEntered = false;
            runState.BossRoomCleared = false;
            runState.EndReason = RunEndReason.None;
            runState.Player = player;
            player.SetMaxHp(PlayerMaxHP);
            player.SetCurrentHp(currentHp);

            Services.WorldPresenter.SetActorRepository(Services.ActorRepository);
            Services.WorldPresenter.BindRun(runState, Services.MapService.CurrentMap);
            Services.WorldPresenter.Refresh();
            Services.HudPresenter.BindRun(runState);
            Services.HudPresenter.SetMessage($"You descend to floor {nextFloor}.");
            Services.AudioCueService.PlayFloorDescend();
            CurrentState = GameState.InRun;
            return true;
        }

        private void UpdateRunResultInput()
        {
            if (Services.InputReader.WasConfirmPressed())
            {
                EnterHub("The echo of return fades, and you stand before the altar again.");
            }
        }

        //액터 생성
        private void BuildRunActors(ActorEntity existingPlayer = null)
        {
            List<ActorEntity> actors = new List<ActorEntity>();

            MapDefinition map = Services.MapService.CurrentMap;
            RunFloorDefinition floorDefinition = Services.MapService.CurrentRunFloor;

            // 이미 런 중인 플레이어가 있다면 해당 플레이어를 사용하고 없다면 생성
            ActorEntity player = existingPlayer;
            if (player == null)
            {
                // 플레이어 Entity 생성
                player = new ActorEntity
                {
                    Id = "player",
                    DisplayName = "Ash Knight",
                    IsEnemy = false,
                    Stats = RunStatCalculator.CreatePlayerStats(),
                };
            }

            player.GridPosition = map.PlayerSpawn;
            player.IsEnemy = false;
            if (player.Stats == null)
            {
                player.Stats = RunStatCalculator.CreatePlayerStats();
            }

            actors.Add(player);

            // 맵 전체 적 순회
            IReadOnlyList<EnemySpawnDefinition> enemySpawns = map.EnemySpawns;
            if (enemySpawns != null && enemySpawns.Count > 0)
            {
                for (int i = 0; i < enemySpawns.Count; i++)
                {
                    // 적 Entity 생성
                    ActorEntity enemy = CreateEnemy(enemySpawns[i], i);
                    if (enemy != null)
                    {
                        actors.Add(enemy);
                    }
                }
            }
            else
            {
                Debug.Log("[GameDirector] No run enemy spawns configured. Only the player will be spawned.");
            }

            // 서비스에 등록
            Services.ActorRepository.SetActors(actors);
        }

        private void BuildRunInteractables()
        {
            MapDefinition map = Services.MapService.CurrentMap;
            SceneInteractableMarker[] sceneMarkers = FindSceneInteractableMarkers();
            if (sceneMarkers.Length > 0)
            {
                List<IInteractable> interactables = new List<IInteractable>();
                for (int i = 0; i < sceneMarkers.Length; i++)
                {
                    SceneInteractableMarker marker = sceneMarkers[i];
                    interactables.Add(new GridInteractable(marker.InteractableType, marker.GridPosition, _ => { }));
                }

                Services.InteractionSystem.SetInteractables(interactables);
                return;
            }

            List<IInteractable> runInteractables = new List<IInteractable>();
            if (map.FloorExitPosition != Vector2Int.zero)
            {
                runInteractables.Add(new GridInteractable(InteractableType.FloorExit, map.FloorExitPosition, _ => { }));
            }

            Services.InteractionSystem.SetInteractables(runInteractables);
        }

        private void BuildHubInteractables()
        {
            MapDefinition map = Services.MapService.CurrentMap;
            SceneInteractableMarker[] sceneMarkers = FindSceneInteractableMarkers();
            if (sceneMarkers.Length > 0)
            {
                List<IInteractable> interactables = new List<IInteractable>();
                for (int i = 0; i < sceneMarkers.Length; i++)
                {
                    SceneInteractableMarker marker = sceneMarkers[i];
                    interactables.Add(new GridInteractable(marker.InteractableType, marker.GridPosition, _ => HandleHubMarkerInteraction(marker.InteractableType)));
                }

                Services.InteractionSystem.SetInteractables(interactables);
                return;
            }

            List<IInteractable> hubInteractables = new List<IInteractable>();
            if (IsMarkerEnabled(map.DungeonEntrancePosition))
            {
                hubInteractables.Add(new GridInteractable(InteractableType.DungeonEntrance, map.DungeonEntrancePosition, _ => StartRun()));
            }

            Services.InteractionSystem.SetInteractables(hubInteractables);
        }

        private void UpdateHubLocationMessage()
        {
            MapDefinition map = Services.MapService.CurrentMap;
            if (IsMarkerEnabled(map.DungeonEntrancePosition) && hubPlayerPosition == map.DungeonEntrancePosition)
            {
                Services.HudPresenter.SetMessage("Move into the dungeon entrance to begin a run.");
                return;
            }

            Services.HudPresenter.SetMessage("The embers of the return altar flicker quietly.");
        }

        private void ApplySceneInteractablePositions()
        {
            MapDefinition map = Services.MapService.CurrentMap;
            SceneInteractableMarker[] sceneMarkers = FindSceneInteractableMarkers();
            for (int i = 0; i < sceneMarkers.Length; i++)
            {
                SceneInteractableMarker marker = sceneMarkers[i];
                switch (marker.InteractableType)
                {
                    case InteractableType.DungeonEntrance:
                        map.DungeonEntrancePosition = marker.GridPosition;
                        break;
                    case InteractableType.FloorExit:
                        map.FloorExitPosition = marker.GridPosition;
                        break;
                }

                if (!map.WalkableCells.Contains(marker.GridPosition))
                {
                    map.WalkableCells.Add(marker.GridPosition);
                }
            }
        }

        private SceneInteractableMarker[] FindSceneInteractableMarkers()
        {
            return Object.FindObjectsByType<SceneInteractableMarker>(FindObjectsSortMode.None);
        }

        private static bool IsMarkerEnabled(Vector2Int position)
        {
            return position != Vector2Int.zero;
        }

        private void HandleHubMarkerInteraction(InteractableType interactableType)
        {
            switch (interactableType)
            {
                case InteractableType.DungeonEntrance:
                    StartRun();
                    break;
            }
        }

        // Enemy Entity 생성
        private static ActorEntity CreateEnemy(EnemySpawnDefinition spawnDefinition, int index)
        {
            if (spawnDefinition == null || spawnDefinition.EnemyDefinition == null)
            {
                Debug.LogWarning($"[GameDirector] Skipping invalid enemy spawn at index={index}.");
                return null;
            }

            EnemyDefinition enemyDefinition = spawnDefinition.EnemyDefinition;
            ActorStats stats = enemyDefinition.Stats.Clone();
            ActorEntity enemy = new ActorEntity
            {
                Id = $"{enemyDefinition.EnemyId}_{index}",
                DisplayName = enemyDefinition.DisplayName,
                GridPosition = spawnDefinition.Position,
                FacingDirection = Vector2Int.up,
                IsEnemy = true,
                Gold = enemyDefinition.BloodReward,
                EnemyDefinition = enemyDefinition,
                Stats = stats,
            };

            enemy.SetMaxHp(stats.MaxHp);
            enemy.SetCurrentHp(stats.MaxHp);

            return enemy;
        }
    }
}
