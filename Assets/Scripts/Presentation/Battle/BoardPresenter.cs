using System;
using System.Collections.Generic;
using System.Linq;
using ProjectS.Core;
using ProjectS.Core.Actions;
using ProjectS.Core.Rules;
using ProjectS.Presentation.Definitions;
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
            public readonly HashSet<UnitView> Moved = new HashSet<UnitView>();
            /// <summary>이 묶음에서 쓰러진 유닛 — 격자 밖으로 나가는 변화가 사망인지 회수인지 가른다.</summary>
            public readonly HashSet<UnitId> Defeated = new HashSet<UnitId>();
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
        private readonly CameraRig rig;

        /// <summary>궁극기 때 줌인하는 반경 (칸).</summary>
        public const float UltimateRadius = 5f;

        /// <summary>아군 이동을 따라갈 때 보이는 반경 (칸).</summary>
        public const float MoveTrackRadius = 11.5f;

        /// <summary>적 턴에 카메라가 따라갈 적 (턴 시작 때 화면 가운데에 가장 가까운 적). 없으면 적 이동은 따라가지 않는다.</summary>
        public UnitId TrackedUnit { get; set; } = UnitId.None;

        /// <summary>연출 속도 배율 (1 = 기본). 빨리 감기용.</summary>
        public float Speed { get; set; } = 1f;

        /// <param name="rig">카메라 (흔들기·궁극기 줌·이동 따라가기). 없어도 된다.</param>
        public BoardPresenter(BoardView board, IBattleFx fx, BuiltBattle built, CameraRig rig = null)
        {
            this.board = board;
            this.fx = fx;
            this.built = built;
            this.rig = rig;
        }

        public bool IsPlaying => active.Count > 0;

        public IPlayback Play(ActionInstance action, ResultBundle bundle)
        {
            var p = new Playback();
            var numbers = built.Rules.Numbers;

            var caster = board.Unit(action.Args.Actor);
            bool ultimate = action.Definition is CardActionDefinition card &&
                            built.CardAssets.TryGetValue(card.Card.Id, out var asset) && (asset.IsUltimate || asset.Cutscene != null);
            if (ultimate)
            {
                built.CardAssets.TryGetValue(((CardActionDefinition)action.Definition).Card.Id, out var ult);
                // 궁극기: 시전자에게 줌인 → 컷씬 → (결과 재생) → 원래 보던 곳으로 줌아웃
                if (caster != null && rig != null)
                    p.Steps.Add(new Step { Duration = 0.45f, Start = () => rig.PushView(caster.Center, UltimateRadius) });
                p.Steps.Add(new Step
                {
                    Duration = CutsceneSeconds,
                    Start = () => fx.Cutscene(ult.Cutscene, ult.DisplayName, CutsceneSeconds),
                });
            }

            if (caster != null && action.Definition.Category == ActionCategory.Card)
            {
                // 동작 그림이 있으면 그 길이의 60% 쯤에서 맞는다 [임시 연출값]
                var attack = CastMotion(caster, action, ultimate);
                float windup = attack != null && !attack.IsEmpty ? Mathf.Clamp(attack.Duration * 0.6f, 0.2f, 0.8f) : 0.2f;
                p.Steps.Add(new Step
                {
                    Duration = windup,
                    Start = () =>
                    {
                        caster.Flash();
                        caster.PlayOnce(attack);
                        fx.Float(caster.Center, action.Definition.Name, new Color(1f, 0.95f, 0.7f));
                    },
                });
            }

            foreach (var defeated in bundle.Changes.OfType<UnitDefeatedChanged>().Where(d => d.After)) p.Defeated.Add(defeated.Unit);
            foreach (var change in bundle.Changes) AddStep(p, change, numbers);

            // 아군 이동, 그리고 적 턴에 고른 적 하나의 이동: 움직이는 말을 반경 10~13칸으로 따라간다 (CLAUDE.md 카메라 연출 기준)
            bool followed = action.Args.Team == Team.Player || (TrackedUnit.IsValid && action.Args.Actor == TrackedUnit);
            if (rig != null && action.Definition.Category == ActionCategory.Move && followed && caster != null)
            {
                p.Steps.Insert(0, new Step { Duration = 0f, Start = () => rig.Track(() => caster.Center, MoveTrackRadius) });
                p.Steps.Add(new Step { Duration = 0f, Start = rig.StopTracking });
            }

            p.Steps.Add(new Step { Duration = 0.1f });
            if (ultimate && caster != null && rig != null)
                p.Steps.Add(new Step { Duration = 0f, Start = rig.PopView });
            active.Add(p);
            Next(p);
            return p;
        }

        /// <summary>카드를 쓸 때의 동작: 궁극기 = ultimate, 피해 효과가 없는 카드 = skill, 그 밖 = attack (비어 있으면 attack).</summary>
        private static SpriteClip CastMotion(UnitView caster, ActionInstance action, bool ultimate)
        {
            var anims = caster.Animations;
            if (anims == null) return null;
            SpriteClip pick = null;
            if (ultimate) pick = anims.ultimate;
            else if (action.Definition is CardActionDefinition card &&
                     !card.Card.Skill.Effects.Any(e => e is DamageEffect || e is AreaFixedDamageEffect))
                pick = anims.skill;
            return pick != null && !pick.IsEmpty ? pick : anims.attack;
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
                            if (p.Held.Add(view))
                            {
                                view.BeginOverride();
                                p.Moved.Add(view);
                                view.PlayLoop(view.Animations?.moveLoop, view.Animations?.moveStart);
                            }

                            view.Face(to - from);
                        },
                        Update = t => view.MoveTo(Vector3.Lerp(from, to, t)),
                    });
                    break;
                }
                case UnitPositionChanged recall when recall.From.HasValue && !recall.To.HasValue && !p.Defeated.Contains(recall.Unit):
                {
                    // 긴급 탈출 장치: 격자 밖으로 회수 (쓰러진 것이 아님)
                    var view = board.Unit(recall.Unit);
                    if (view == null) return;
                    p.Steps.Add(new Step
                    {
                        Duration = 0.4f,
                        Start = () =>
                        {
                            Hold(p, view);
                            fx.Float(view.Center, "회수", new Color(0.6f, 0.9f, 1f));
                        },
                        Update = t => view.SetAlpha(1f - t),
                    });
                    break;
                }
                case UnitPositionChanged redeploy when !redeploy.From.HasValue && redeploy.To.HasValue:
                {
                    var world = BoardView.World(redeploy.To.Value);
                    p.Steps.Add(new Step { Duration = 0.25f, Start = () => fx.Float(world, "재배치", new Color(0.6f, 0.9f, 1f)) });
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
                                view.PlayOnce(view.Animations?.hit);
                                // 최대 HP 의 10% 를 넘는 피해부터 세게 흔든다 [임시 연출값]
                                rig?.Shake(amount * 10 >= view.Last.MaxHp ? 0.6f : 0.25f);
                            }
                            fx.Float(view.Center, damage ? $"-{amount}" : $"+{amount}",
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
                        Start = () => fx.Float(view.Center, GameText.Status(status.StatusId, built.Passives), new Color(0.85f, 0.6f, 1f)),
                    });
                    break;
                }
                case UnitStatusChanged shield when shield.Before.HasValue && shield.After.HasValue &&
                                                   shield.After.Value.Amount < shield.Before.Value.Amount:
                {
                    // 보호막이 피해를 막았다 (양이 줄어든 변화). 기간이 끝나 사라지는 것은 양 변화 없이 바로 지워진다.
                    var view = board.Unit(shield.Unit);
                    if (view == null) return;
                    long absorbed = numbers.ToDisplay(shield.Before.Value.Amount - shield.After.Value.Amount);
                    p.Steps.Add(new Step
                    {
                        Duration = 0.25f,
                        Start = () =>
                        {
                            view.Flash();
                            view.PlayOnce(view.Animations?.hit);
                            fx.Float(view.Center, $"보호막 -{absorbed}", new Color(0.85f, 0.92f, 1f));
                        },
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
                foreach (var view in p.Moved) view.StopLoop(view.Animations?.moveStop);
                foreach (var view in p.Held) view.EndOverride();
                p.Done = true;
                return;
            }

            p.Steps[p.Index].Start?.Invoke();
        }
    }
}
