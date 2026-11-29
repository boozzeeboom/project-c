namespace ProjectC.Audio
{
    /// <summary>
    /// Тип поверхности под ногами. None = звука шага нет (поверхность ещё не назначена).
    /// Новые поверхности добавлять здесь и заполнять в FootstepSoundBank — код игрока менять не нужно.
    /// </summary>
    public enum FootstepSurfaceType
    {
        None = 0,
        Metal = 1,
        Wood = 2,
        Stone = 3,
        Grass = 4,
        Sand = 5,
        Dirt = 6,
    }
}
