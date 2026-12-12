// Project C: единая семантика видимости/изучаемости навыка (T-CB20/K01,K04).
// Раньше существовали ТРИ разных клиентских гейта (SkillTreeWindow: все prereq;
// SocialSkillTreeWindow: любой prereq; CharacterWindow: строгий known) и ни одного
// серверного — скрытый скилл учился прямым RPC. Теперь сервер (SkillsWorld.TryLearnSkill)
// и оба дерева зовут этот один предикат.
//
// Семантика:
//   AlwaysVisible                     → виден всегда
//   изучен или известен (known)       → виден
//   knowledgeUnlockId пуст, нет prereq (корень) → виден (учим за XP/тиры; сервер их проверяет)
//   knowledgeUnlockId пуст, все prereq изучены → виден
//   иначе (есть внешний источник знания, либо не все prereq) → скрыт

using System.Collections.Generic;

namespace ProjectC.Skills
{
    public static class SkillVisibility
    {
        public static bool IsVisible(SkillNodeConfig cfg, IReadOnlyCollection<string> learned, IReadOnlyCollection<string> known)
        {
            if (cfg == null || string.IsNullOrEmpty(cfg.skillId)) return false;
            if (cfg.knowledgeUnlockType == KnowledgeUnlockType.AlwaysVisible) return true;
            if (Contains(learned, cfg.skillId)) return true;
            if (Contains(known, cfg.skillId)) return true;

            // Внешний источник знания (предмет/NPC/квест id) — без него не виден.
            if (!string.IsNullOrEmpty(cfg.knowledgeUnlockId)) return false;

            // Корень без источника знания — стартовый навык, виден всегда.
            if (cfg.prerequisites == null || cfg.prerequisites.Length == 0) return true;

            // Дочерний без источника — виден, когда ВСЕ предпосылки изучены.
            for (int i = 0; i < cfg.prerequisites.Length; i++)
            {
                var prereq = cfg.prerequisites[i];
                if (prereq != null && !Contains(learned, prereq.skillId)) return false;
            }
            return true;
        }

        private static bool Contains(IReadOnlyCollection<string> set, string id)
        {
            if (set == null || string.IsNullOrEmpty(id)) return false;
            if (set is HashSet<string> hs) return hs.Contains(id);
            foreach (var s in set)
                if (s == id) return true;
            return false;
        }
    }
}
