using System;
using System.Collections.Generic;
using ProjectS.Core;
using UnityEngine;

namespace ProjectS.Presentation.Definitions
{
    /// <summary>
    /// 스테이지 정의 에셋 (설계서 1.1, 1.2). 좌표는 모두 기획 표기(1부터)로 적고, 전투 초기화 때 GridCoord.FromDesign 으로 바꾼다.
    /// 값은 모두 임시값이다. 만들기: Project 창 우클릭 > Create > Project S > 스테이지 정의.
    /// </summary>
    [CreateAssetMenu(menuName = "Project S/스테이지 정의", fileName = "StageDefinition")]
    public sealed class StageDefinitionAsset : ScriptableObject
    {
        [Serializable]
        public sealed class EnemyPlacement
        {
            public UnitDefinitionAsset unit;

            [Tooltip("기획 표기 x (1부터)")] [Min(1)] public int x = 1;
            [Tooltip("기획 표기 y (1부터)")] [Min(1)] public int y = 1;

            public GridCoord Coord => GridCoord.FromDesign(x, y);
        }

        [SerializeField] private string stageId = "stage";
        [SerializeField] private string displayName = "스테이지";

        [Tooltip("임무 설명 (스테이지 선택·전투 화면에 띄운다)")]
        [SerializeField, TextArea(1, 3)] private string mission = "";

        [Tooltip("스테이지 선택 화면 오른쪽의 이야기 글. 비우면 임무 설명을 쓴다")]
        [SerializeField, TextArea(2, 6)] private string story = "";

        [Header("맵")]
        [SerializeField, Min(1)] private int width = 20;
        [SerializeField, Min(1)] private int height = 20;

        [Tooltip("바닥 타일 그림. 비우면 색 칸으로 그린다")]
        [SerializeField] private Sprite groundTile;

        [Header("적 (배치 순서 = 이 목록 순서, 12.5)")]
        [SerializeField] private List<EnemyPlacement> enemies = new List<EnemyPlacement>();

        [Header("아군 배치 구역 (기획 표기, 양 끝 포함)")]
        [SerializeField, Min(1)] private int deployMinX = 1;
        [SerializeField, Min(1)] private int deployMaxX = 20;
        [SerializeField, Min(1)] private int deployMinY = 18;
        [SerializeField, Min(1)] private int deployMaxY = 20;

        [Header("규칙")]
        [Tooltip("출전 인원")]
        [SerializeField, Min(1)] private int partySize = 3;

        [Tooltip("이 턴 수의 적 턴이 끝나면 패배. 0 이면 제한 없음")]
        [SerializeField, Min(0)] private int turnLimit = 10;

        [Tooltip("SP(기획 문서의 '코스트') 최대치. 매 플레이어 턴 시작 때 이 값으로 채운다")]
        [SerializeField, Min(0)] private int spMax = 10;

        [Tooltip("첫 패: 전투 시작(1턴) 때 패가 이 장수가 될 때까지 뽑는다")]
        [SerializeField, Min(0)] private int handSize = 5;

        [Tooltip("2턴부터 플레이어 턴 시작마다 뽑는 장수")]
        [SerializeField, Min(0)] private int drawPerTurn = 2;

        [Tooltip("패 한도. 카드 효과로는 넘길 수 있고, 턴 종료 때 넘는 만큼 먼저 뽑은 카드부터 버린다")]
        [SerializeField, Min(0)] private int handLimit = 6;

        public string StageId => string.IsNullOrEmpty(stageId) ? name : stageId;
        public string DisplayName => displayName;
        public string Mission => mission;
        public string Story => string.IsNullOrEmpty(story) ? mission : story;
        public int Width => width;
        public int Height => height;
        public Sprite GroundTile => groundTile;
        public IReadOnlyList<EnemyPlacement> Enemies => enemies;
        public int PartySize => partySize;
        public int TurnLimit => turnLimit;
        public int SpMax => spMax;
        public int InitialHand => handSize;
        public int DrawPerTurn => drawPerTurn;
        public int HandLimit => handLimit;

        /// <summary>배치 구역 안인지 (내부 좌표).</summary>
        public bool IsDeployable(GridCoord c)
        {
            c.ToDesign(out int x, out int y);
            return x >= deployMinX && x <= deployMaxX && y >= deployMinY && y <= deployMaxY && x <= width && y <= height;
        }

        /// <summary>배치 구역의 칸 (내부 좌표), 위쪽 줄부터 왼쪽에서 오른쪽으로.</summary>
        public IEnumerable<GridCoord> DeployTiles()
        {
            for (int y = deployMinY; y <= Math.Min(deployMaxY, height); y++)
            for (int x = deployMinX; x <= Math.Min(deployMaxX, width); x++)
                yield return GridCoord.FromDesign(x, y);
        }
    }
}
