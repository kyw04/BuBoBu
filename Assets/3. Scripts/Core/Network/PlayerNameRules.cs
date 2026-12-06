using System;
using System.Text;
using UnityEngine;
using Random = UnityEngine.Random;

namespace PangPangShotNetwork
{
    // 플레이어 이름 규칙: 메뉴에서 입력 → 연결 토큰으로 서버 전달 → 서버가 정리해서 Entity에 동기화
    public static class PlayerNameRules
    {
        public const int MaxLength = 12;
        private const string PrefsKey = "PlayerName";

        // 빈 이름이면 플레이어000 ~ 플레이어999
        public static string RandomName() => $"플레이어{Random.Range(0, 1000):D3}";

        // 앞뒤 공백 제거, 리치 텍스트 태그 문자(<, >) 제거, 길이 제한
        public static string Sanitize(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return string.Empty;

            var sb = new StringBuilder(MaxLength);
            foreach (char c in name.Trim())
            {
                if (c == '<' || c == '>' || char.IsControl(c)) continue;
                sb.Append(c);
                if (sb.Length >= MaxLength) break;
            }
            return sb.ToString().Trim();
        }

        public static string OrRandom(string name)
        {
            string clean = Sanitize(name);
            return clean.Length > 0 ? clean : RandomName();
        }

        // 이 실행(프로세스)의 고유 ID. 게임 중에 나갔다가 다시 들어오면 서버가 이 값으로 원래 캐릭터를 돌려줌
        // (같은 PC에서 클라이언트를 여러 개 띄워도 겹치지 않도록 저장하지 않고 실행마다 새로 만듦)
        public static readonly Guid ClientId = Guid.NewGuid();
        private const int ClientIdLength = 16;

        // 연결 토큰 = 클라이언트 ID(16바이트) + 이름(UTF-8)
        public static byte[] ToToken(string name)
        {
            byte[] id = ClientId.ToByteArray();
            byte[] nameBytes = Encoding.UTF8.GetBytes(Sanitize(name));
            var token = new byte[ClientIdLength + nameBytes.Length];
            Buffer.BlockCopy(id, 0, token, 0, ClientIdLength);
            Buffer.BlockCopy(nameBytes, 0, token, ClientIdLength, nameBytes.Length);
            return token;
        }

        public static string FromToken(byte[] token)
            => token == null || token.Length <= ClientIdLength
                ? string.Empty
                : Sanitize(Encoding.UTF8.GetString(token, ClientIdLength, token.Length - ClientIdLength));

        // 토큰이 없거나 짧으면 Guid.Empty (다시 들어와도 알아볼 수 없음)
        public static Guid ClientIdFromToken(byte[] token)
        {
            if (token == null || token.Length < ClientIdLength) return Guid.Empty;
            var id = new byte[ClientIdLength];
            Buffer.BlockCopy(token, 0, id, 0, ClientIdLength);
            return new Guid(id);
        }

        public static string LoadSaved() => PlayerPrefs.GetString(PrefsKey, string.Empty);

        public static void Save(string name)
        {
            PlayerPrefs.SetString(PrefsKey, name);
            PlayerPrefs.Save();
        }
    }
}
