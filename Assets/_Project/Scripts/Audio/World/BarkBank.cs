using UnityEngine;

namespace ProjectC.Audio
{
    /// <summary>
    /// T-SOUND10: банк реплик одного языка/темы с весом выбора.
    /// Город держит отдельные банки RU/EN/ZH и общие «жизнь над облаками»;
    /// фермы — свой тематический банк плюс общий. Вес определяет, как часто
    /// банк попадает в случайный выбор реплики.
    /// </summary>
    public struct BarkBank
    {
        public AudioClip[] Clips;
        public float Weight;

        public BarkBank(AudioClip[] clips, float weight)
        {
            Clips = clips ?? System.Array.Empty<AudioClip>();
            Weight = Mathf.Max(0f, weight);
        }

        public bool HasClips => Clips != null && Clips.Length > 0;
    }
}
