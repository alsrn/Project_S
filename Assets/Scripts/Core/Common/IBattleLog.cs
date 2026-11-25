namespace ProjectS.Core
{
    /// <summary>
    /// Core 의 로그 출구. Core 는 UnityEngine 을 참조하지 않으므로 Presentation 이 Unity 콘솔용 구현을 넘긴다.
    /// Error 는 정상 흐름에서 나오면 안 되는 상황(문 2 정합성 불일치, 연쇄 깊이 상한 도달 등)에만 쓴다.
    /// </summary>
    public interface IBattleLog
    {
        void Info(string message);
        void Warning(string message);
        void Error(string message);
    }

    public sealed class NullBattleLog : IBattleLog
    {
        public void Info(string message) { }
        public void Warning(string message) { }
        public void Error(string message) { }
    }
}
