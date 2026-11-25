using ProjectS.Core;
using UnityEngine;

namespace ProjectS.Presentation
{
    /// <summary>Core 로그를 Unity 콘솔로 보낸다.</summary>
    public sealed class UnityBattleLog : IBattleLog
    {
        public void Info(string message) => Debug.Log($"[Battle] {message}");
        public void Warning(string message) => Debug.LogWarning($"[Battle] {message}");
        public void Error(string message) => Debug.LogError($"[Battle] {message}");
    }
}
