using System;
using System.Collections.Generic;
using UnityEngine;

namespace ProjectS.Presentation.Definitions
{
    /// <summary>
    /// 프레임 그림 묶음 하나 (도트 애니메이션). Animator 없이 화면 코드가 순서대로 넘겨 그린다.
    /// 메뉴 Project S > 아트 > 데이터에 아트 연결 이 Assets/Art/Characters/{이름}/Anim/{동작}/ 의 프레임으로 채운다.
    /// </summary>
    [Serializable]
    public sealed class SpriteClip
    {
        public List<Sprite> frames = new List<Sprite>();

        [Tooltip("초당 프레임")]
        [Min(1)] public float fps = 12f;

        public bool IsEmpty => frames == null || frames.Count == 0;
        public float Duration => IsEmpty ? 0f : frames.Count / Mathf.Max(1f, fps);

        public Sprite Frame(float time, bool loop)
        {
            if (IsEmpty) return null;
            int index = Mathf.FloorToInt(time * fps);
            index = loop ? index % frames.Count : Mathf.Min(index, frames.Count - 1);
            return frames[Mathf.Max(0, index)];
        }
    }

    /// <summary>
    /// 캐릭터 한 명의 동작별 프레임 묶음. 비어 있는 동작은 전장 말 그림 그대로 둔다.
    /// 카드를 쓸 때의 동작 (BoardPresenter): 궁극기 카드 = ultimate, 피해 효과가 없는 카드 = skill, 그 밖 = attack.
    /// skill·ultimate 가 비어 있으면 attack 을 쓴다.
    /// </summary>
    [Serializable]
    public sealed class UnitAnimations
    {
        public SpriteClip attack = new SpriteClip();
        public SpriteClip hit = new SpriteClip();
        public SpriteClip moveStart = new SpriteClip();
        public SpriteClip moveLoop = new SpriteClip();
        public SpriteClip moveStop = new SpriteClip();
        public SpriteClip skill = new SpriteClip();
        public SpriteClip ultimate = new SpriteClip();
    }
}
