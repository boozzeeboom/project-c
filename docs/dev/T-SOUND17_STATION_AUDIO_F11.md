# T-SOUND17: звуки станций (Prefabs/Stations) в F11 «Город»

## Проблема

У каждого префаба из `Assets/_Project/Prefabs/Stations` свой `*Audio`-компонент
со своими громкостями петель/акцентов (`[Header("Громкость (F11)")]`), но в
`RuntimeAudioTuner` (F11) станций не было — крутить можно было только правкой
префаба в редакторе. Особенно громко слышны ветряки (`WindTurbineAudio`).

Факт: у всех станционных аудио есть `MasterVolume`, но его никто не
выставляет, а у части классов акценты/петли его вообще не учитывают.

## Решение (паттерн SteamworksAmbientAudio.GlobalVolume)

- В каждый станционный аудио-класс добавляется статический `GlobalVolume`
  (множитель типа станции, дефолт 1 = текущие префабные громкости) и реестр
  живых экземпляров (`HashSet` в OnEnable/OnDisable): сеттер статика сразу
  переприменяет громкости играющих петель.
- Эффективная громкость = префабная × инстансный `MasterVolume` × `GlobalVolume`.
  Петли с fade-in пересчитывают цель каждый кадр, акценты умножают на месте.
- F11, раздел «ГОРОД»: 9 ползунков (мельницы, VEIL, воздухо-, водоочистители,
  водонакопители, тарелка, башни связи, док-краны, жизнеобеспечение) 0…2×
  и строка-диагностика с числом живых экземпляров по типам.
- Значения едут существующим путём: PlayerPrefs-пресет F11 + `AudioMixProfile`
  (поля `station*Volume`, дефолт 1) → `AudioMixDefaultsApplier` в релизе.

Классы: WindTurbineAudio, VeilFactoryAudio, AirPurifierAudio,
WaterPurifierAudio, WaterStorageAudio, SatelliteDishAudio, CommTowerAudio,
DockCraneAudio, LifeSupportAudio. Крафт-столы уже были в F11 (T-CRAFT-AUDIO01),
у ParomStation своего звука нет. Префабы не трогаем.
