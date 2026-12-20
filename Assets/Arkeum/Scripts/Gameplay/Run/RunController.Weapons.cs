using System.Collections.Generic;
using Arkeum.Production.Gameplay.Actors;
using Arkeum.Production.Gameplay.Timing;
using UnityEngine;

namespace Arkeum.Production.Gameplay.Run
{
    public sealed partial class RunController
    {
        private void AddTarget(List<WeaponAttackContext> hits, WeaponDefinition weapon, Vector2Int facing, Vector2Int offset)
        {
            if (offset == Vector2Int.zero) return;
            Vector2Int origin = CurrentRun.Player.GridPosition;
            Vector2Int cell = origin + (weapon.RotateAttackByFacing
                ? EnemyAttackPatternDefinition.RotateOffset(offset, facing) : offset);
            if (!Blocked(origin, cell) &&
                actorRepository.TryGetEnemyAt(cell, out ActorEntity enemy) && !ContainsDefender(hits, enemy))
                hits.Add(BuildWeaponAttackContext(enemy, weapon, facing, offset));
        }

        private bool Blocked(Vector2Int origin, Vector2Int cell)
        {
            if (mapService.BlocksAttack(cell) || mapService.BlocksAttackBetween(origin, cell)) return true;
            // The grid line test only samples exact lattice points. Check both crossed tiles for 2-by-1 diagonals.
            Vector2Int delta = cell - origin;
            if (Mathf.Abs(delta.x) + Mathf.Abs(delta.y) != 3 || delta.x == 0 || delta.y == 0)
                return false;
            Vector2Int step = Mathf.Abs(delta.x) == 2
                ? new Vector2Int(delta.x / 2, 0) : new Vector2Int(0, delta.y / 2);
            return mapService.BlocksAttack(origin + step) || mapService.BlocksAttack(cell - step);
        }

        private void ResolveWeaponHits(IReadOnlyList<WeaponAttackContext> targets)
        {
            WeaponAttackContext first = targets[0];
            if (first.TimingResult.Grade == TimingResultGrade.Failed) return;
            bool success = first.TimingResult.Grade == TimingResultGrade.Success;
            WeaponStyle style = first.Weapon != null ? first.Weapon.Style : WeaponStyle.None;
            Vector2Int facing = first.FacingDirection;
            var hits = new List<WeaponAttackContext>(targets);

            if (style == WeaponStyle.Hondeung)
            {
                Vector2Int center = first.Defender.GridPosition;
                Ignite(center);
                if (success)
                {
                    foreach (Vector2Int delta in CardinalSteps)
                    {
                        Vector2Int offset = first.WeaponOffset + delta;
                        Vector2Int cell = center + EnemyAttackPatternDefinition.RotateOffset(delta, facing);
                        if (offset == Vector2Int.zero || !mapService.IsWalkableCell(cell) ||
                            Blocked(CurrentRun.Player.GridPosition, cell))
                            continue;
                        Ignite(cell);
                        AddTarget(hits, first.Weapon, facing, offset);
                    }
                }
            }

            // Move the farthest targets first so a row can retreat as a group.
            if (style == WeaponStyle.Museon)
                hits.Sort((a, b) => b.WeaponOffset.x.CompareTo(a.WeaponOffset.x));

            foreach (WeaponAttackContext hit in hits)
            {
                ActorEntity enemy = hit.Defender;
                if (!enemy.IsAlive) continue;
                hit.TimingResult = first.TimingResult;
                switch (style)
                {
                    case WeaponStyle.Jangdo:
                        if (enemy.CurrentHp == enemy.Stats.MaxHp) hit.AttackPower++;
                        break;
                    case WeaponStyle.Hwando:
                        if (CurrentRun.MovedLastTurn) hit.AttackPower++;
                        break;
                    case WeaponStyle.Cheolpyeon:
                        if (enemy.PendingEnemyAction is EnemyActionType.Attack or EnemyActionType.BossCharge
                            or EnemyActionType.BossCloseAttack or EnemyActionType.BossSpaceCut) hit.AttackPower++;
                        if (success)
                        {
                            EnemyBehaviorActions.ClearPreparation(enemy);
                            enemy.SkipNextAction = true;
                        }
                        break;
                    case WeaponStyle.Sinbangul:
                        if (success)
                        {
                            hit.AttackPower += enemy.Resonance;
                            enemy.Resonance = 0;
                        }
                        else enemy.Resonance = Mathf.Min(3, enemy.Resonance + 1);
                        break;
                }

                int damage = combatSystem.ResolvePlayerAttack(CurrentRun, CurrentRun.Player, enemy, hit);
                RecordHit(enemy, damage);
                if (style == WeaponStyle.Museon && enemy.IsAlive && enemy.EnemyDefinition?.IsBoss != true)
                {
                    for (int step = 0; step < (success ? 2 : 1); step++)
                    {
                        Vector2Int next = enemy.GridPosition + facing;
                        if (!mapService.IsEnemyWalkable(next) || actorRepository.IsOccupied(next)) break;
                        enemy.GridPosition = next;
                        EnemyBehaviorActions.ClearPreparation(enemy);
                    }
                }
            }

            if (!success) return;
            if (style == WeaponStyle.Jangdo && !first.Defender.IsAlive)
            {
                var follow = new List<WeaponAttackContext>();
                foreach (var offset in FollowUpOffsets)
                {
                    AddTarget(follow, first.Weapon, facing, offset);
                    if (follow.Count == 0) continue;
                    ResolveWeaponHits(follow);
                    break;
                }
            }
            if (style == WeaponStyle.Hwando)
            {
                Vector2Int behind = first.Defender.GridPosition + facing;
                if (!mapService.IsWalkable(behind) || actorRepository.IsOccupied(behind) ||
                    mapService.TryGetShopOffer(behind, out _)) return;
                CurrentRun.Player.GridPosition = behind;
                LastActionFeedback |= RunActionFeedback.PlayerMoved;
                if (!TryTeleportByShopMarker() && !TrySealBossRoomIfNeeded()) TryAutoPickupAtPlayerPosition();
            }
        }

        private static readonly Vector2Int[] CardinalSteps =
            { Vector2Int.right, Vector2Int.up, Vector2Int.down, Vector2Int.left };
        private static readonly Vector2Int[] FollowUpOffsets =
            { new Vector2Int(2, 0), Vector2Int.up, Vector2Int.down, Vector2Int.left };

        private void Ignite(Vector2Int cell)
        {
            CurrentRun.Flames.RemoveAll(f => f.Cell == cell);
            CurrentRun.Flames.Add(new SpiritFlame { Cell = cell, Turns = 2 });
        }

        private void TickFlames()
        {
            var flames = CurrentRun.Flames;
            for (int i = flames.Count - 1; i >= 0; --i)
            {
                SpiritFlame flame = flames[i];
                if (actorRepository.TryGetEnemyAt(flame.Cell, out var enemy) && enemy.IsAlive)
                    RecordHit(enemy, combatSystem.ApplyFixedDamage(enemy, 1));
                if (--flame.Turns == 0) flames.RemoveAt(i);
                else flames[i] = flame;
            }
        }

        private void RecordHit(ActorEntity enemy, int damage)
        {
            if (damage <= 0) return;
            if (!damagedEnemyCells.Contains(enemy.GridPosition)) damagedEnemyCells.Add(enemy.GridPosition);
            LastActionFeedback |= RunActionFeedback.EnemyDamaged;
            if (enemy.IsAlive) return;
            activeProfile?.AddGold(enemy.Gold);
            LastActionFeedback |= RunActionFeedback.EnemyDefeated;
        }
    }
}
