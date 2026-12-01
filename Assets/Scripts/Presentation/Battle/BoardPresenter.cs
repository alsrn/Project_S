using System;
using System.Collections.Generic;
using ProjectS.Core;
using ProjectS.Core.Actions;
using ProjectS.Core.Rules;
using UnityEngine;

namespace ProjectS.Presentation.Battle
{
    /// <summary>
    /// 전장 연출 (설계서 4.3). 결과 묶음을 순서대로 재생한다: (궁극기 컷씬) → 시전 → 상태 변화마다 한 단계 → 복귀 = 필수 연출 경계.
    /// 장부를 바꾸거나 규칙을 판정하지 않는다. 재생 중인 말은 연출이 쥐고 있다가 경계에서 놓는다 —
    /// 같은 프레임에 ActionManager 가 원본에 반영하고 화면이 표시 창구 값으로 다시 그린다.
    /// HP 바 같은 화면 값은 경계에서 바뀐다 (4.4). 연출이 띄우는 숫자는 재생 중인 결과 그 자체다.
    /// 재생 묶음(적 이동)은 행동마다 재생이 따로 돌아 동시에 움직인다 (7.3).
    /// </summary>
    public sealed class BoardPresenter : IActionPresenter
    {
        private sealed class Step
        {
            public float Duration;
            public Action Start;
            public Action<float> Update;
        }

        private sealed class Playback : IPlayback
        {
            public readonly List<Step> Steps = new List<Step>();
            public readonly HashSet<UnitView> Held = new HashSet<UnitView>();
            public int Index = -1;
            public float Time;
            public bool Done;

            public bool BoundaryReached => Done;
        }

        public const float MoveSecondsPerTile = 0.12f;
        public const float CutsceneSeconds = 1.4f;

        private readonly BoardView board;
        private readonly IBattleFx fx;
        private readonly BuiltBattle built;
        private readonly List<Playback> active = new List<Playback>();
        private readonly Action<float> shake;

        /// <summary>연출 속도 배율 (1 = 기본). 빨리 감기용.</summary>
        public float Speed { get; set; } = 1f;

        /// <param name="shake">화면 흔들기 (CameraRig.Shake). 없어도 된다.</param>
        public BoardPresenter(BoardView board, IBattleFx fx, BuiltBattle built, Action<float> shake = null)
        {
            this.board = board;
            this.fx = fx;
            this.built = built;
            this.shake = shake;
        }

        public bool IsPlaying => active.Count > 0;

        public IPlayback Play(ActionInstance action, ResultBundle bundle)
        {
            var p = new Playback();
            var numbers = built.Rules.Numbers;

            if (action.Definition is CardActionDefinition card &&
                built.CardAssets.TryGetValue(card.Card.Id, out var asset) && (asset.IsUltimate || asset.Cutscene != null))
                p.Steps.Add(new Step
                {
                    Duration = CutsceneSeconds,
                    Start = () => fx.Cutscene(asset.Cutscene, asset.DisplayName, CutsceneSeconds),
                });

            var caster = board.Unit(action.Args.Actor);
            if (caster != null && action.Definition.Category == ActionCategory.Card)
                p.Steps.Add(new Step
                {
                    Duration = 0.2f,
                    Start = () =>
                    {
                        caster.Flash();
                        fx.Float(caster.WorldPosition, action.Definition.Name, new Color(1f, 0.95f, 0.7f));
                    },
                });

            foreach (var change in bundle.Changes) AddStep(p, change, numbers);

            p.Steps.Add(new Step { Duration = 0.1f });
            active.Add(p);
            Next(p);
            return p;
        }

        private void AddStep(Playback p, StateChange change, NumberRules numbers)
        {
            switch (change)
            {
                case UnitPositionChanged move when move.From.HasValue && move.To.HasValue:
                {
                    var view = board.Unit(move.Unit);
                    if (view == null) return;
                    var from = BoardView.World(move.From.Value);
                    var to = BoardView.World(move.To.Value);
                    p.Steps.Add(new Step
                    {
                        Duration = MoveSecondsPerTile,
                        Start = () =>
                        {
                            Hold(p, view);
                            view.Face(to - from);
                        },
                        Update = t => view.MoveTo(Vector3.Lerp(from, to, t)),
                    });
                    break;
                }
                case UnitHpChanged hp:
                {
                    var view = board.Unit(hp.Unit);
                    if (view == null) return;
                    bool damage = hp.Delta < Fixed.Zero;
                    long amount = numbers.ToDisplay(damage ? Fixed.Zero - hp.Delta : hp.Delta);
                    p.Steps.Add(new Step
                    {
                        Duration = 0.25f,
                        Start = () =>
                        {
                            if (damage)
                            {
                                view.Flash();
                                // 최대 HP 의 10% 를 넘는 피해부터 세게 흔든다 [임시 연출값]
                                shake?.Invoke(amount * 10 >= view.Last.MaxHp ? 0.6f : 0.25f);
                            }
                            fx.Float(view.WorldPosition, damage ? $"-{amount}" : $"+{amount}",
                                damage ? new Color(1f, 0.35f, 0.3f) : new Color(0.4f, 1f, 0.5f));
                        },
                    });
                    break;
                }
                case UnitDefeatedChanged defeated when defeated.After:
                {
                    var view = board.Unit(defeated.Unit);
                    if (view == null) return;
                    p.Steps.Add(new Step
                    {
                        Duration = 0.4f,
                        Start = () => Hold(p, view),
                        Update = t => view.SetAlpha(1f - t),
                    });
                    break;
                }
                case UnitStatusChanged status when status.After.HasValue && !status.Before.HasValue:
                {
                    var view = board.Unit(status.Unit);
                    if (view == null) return;
                    p.Steps.Add(new Step
                    {
                        Duration = 0.12f,
                        Start = () => fx.Float(view.WorldPosition, GameText.Status(status.StatusId, built.Passives), new Color(0.85f, 0.6f, 1f)),
                    });
                    break;
                }
                case MapObjectHpChanged objectHp:
                {
                    if (!board.TryGetObjectPosition(objectHp.MapObject, out var world)) return;
                    long amount = numbers.ToDisplay(Fixed.Zero - objectHp.Delta);
                    p.Steps.Add(new Step
                    {
                        Duration = 0.2f,
                        Start = () => fx.Float(world, $"-{amount}", new Color(1f, 0.6f, 0.4f)),
                    });
                    break;
                }
                case TurnChanged turn:
                    p.Steps.Add(new Step
                    {
                        Duration = 0.9f,
                        Start = () => fx.Banner(turn.TeamAfter == Team.Player ? $"플레이어 턴 {turn.NumberAfter}" : "적 턴", 1.1f),
                    });
                    break;
            }
        }

        private static void Hold(Playback p, UnitView view)
        {
            if (p.Held.Add(view)) view.BeginOverride();
        }

        public void Advance(float deltaTime)
        {
            float dt = deltaTime * Mathf.Max(0.1f, Speed);
            foreach (var p in active)
            {
                if (p.Done) continue;
                p.Time += dt;
                while (!p.Done)
                {
                    var step = p.Steps[p.Index];
                    float t = step.Duration <= 0f ? 1f : Mathf.Clamp01(p.Time / step.Duration);
                    step.Update?.Invoke(t);
                    if (t < 1f) break;
                    p.Time -= step.Duration;
                    Next(p);
                }
            }

            active.RemoveAll(p => p.Done);
        }

        /// <summary>다음 단계로. 마지막 단계가 끝나면 쥐고 있던 말을 놓고 경계를 보고한다.</summary>
        private static void Next(Playback p)
        {
            p.Index++;
            if (p.Index >= p.Steps.Count)
            {
                foreach (var view in p.Held) view.EndOverride();
                p.Done = true;
                return;
            }

            p.Steps[p.Index].Start?.Invoke();
        }
    }
}
