namespace ProjectS.Core.State
{
    /// <summary>
    /// 단일 장부 (설계서 2장). 전장의 모든 현재 사실을 담는 순수 C# 데이터다.
    ///
    /// - 씬 오브젝트를 참조하지 않는다. 화면은 이 장부를 읽어서 그리기만 한다.
    /// - 엔티티끼리는 ID 로 가리킨다.
    /// - Clone() 은 깊은 복사다. 하위 기록에 필드를 추가하면 그 기록의 Clone() 과 복사 테스트(CopyIsolationTests)도 고친다.
    /// - 외부 어셈블리에서는 읽기만 할 수 있다. 원본이 바뀌는 경로는 세 가지뿐이다 (2.3):
    ///   전투 시작 초기화(BattleSetup), 결과 반영(문 2, ResultApplier), 예약 절차(ResourceSystem.Reserve/Release).
    /// </summary>
    public sealed class BattleState
    {
        public GridRecord Grid { get; }
        public UnitsRecord Units { get; }
        public MapObjectsRecord MapObjects { get; }
        public ResourceRecord Resources { get; }
        public CardZoneRecord Cards { get; }
        public TurnRecord Turn { get; }
        public TallyRecord Tally { get; }
        public DiscoveryRecord Discovery { get; }

        internal BattleState(int width, int height)
            : this(new GridRecord(width, height), new UnitsRecord(), new MapObjectsRecord(), new ResourceRecord(),
                new CardZoneRecord(), new TurnRecord(), new TallyRecord(), new DiscoveryRecord())
        {
        }

        private BattleState(GridRecord grid, UnitsRecord units, MapObjectsRecord mapObjects, ResourceRecord resources,
            CardZoneRecord cards, TurnRecord turn, TallyRecord tally, DiscoveryRecord discovery)
        {
            Grid = grid;
            Units = units;
            MapObjects = mapObjects;
            Resources = resources;
            Cards = cards;
            Turn = turn;
            Tally = tally;
            Discovery = discovery;
        }

        /// <summary>깊은 복사. 사본을 어떻게 고쳐도 원본에는 영향이 없다.</summary>
        public BattleState Clone() => new BattleState(Grid.Clone(), Units.Clone(), MapObjects.Clone(), Resources.Clone(),
            Cards.Clone(), Turn.Clone(), Tally.Clone(), Discovery.Clone());
    }
}
