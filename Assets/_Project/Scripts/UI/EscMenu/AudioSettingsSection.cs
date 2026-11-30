// Project C: Audio Settings Section (T-ESC03b, T-SOUND09)
// Страница настроек звука внутри EscMenu.
using UnityEngine.UIElements;
using ProjectC.Core;

namespace ProjectC.UI.EscMenu
{
    /// <summary>
    /// Страница «Звук»: общая громкость через AudioListener.volume,
    /// остальные каналы — группы общего AudioMixer (T-SOUND09).
    /// </summary>
    public static class AudioSettingsSection
    {
        public static VisualElement Create()
        {
            var panel = new VisualElement();
            panel.style.flexDirection = FlexDirection.Column;

            // --- Общая громкость ---
            panel.Add(SettingsWidgets.CreateSectionHeader("ui.esc_menu.section.volume"));

            panel.Add(SettingsWidgets.CreateSlider("ui.esc_menu.label.master_volume", 0f, 1f,
                SettingsManager.MasterVolume,
                v => SettingsManager.SetMasterVolume(v)));

            // --- Каналы микшера ---
            panel.Add(SettingsWidgets.CreateSectionHeader("ui.esc_menu.section.channels"));
            panel.Add(SettingsWidgets.CreateSlider("ui.esc_menu.label.music", 0f, 1f,
                SettingsManager.MusicVolume,
                v => SettingsManager.SetMusicVolume(v)));
            panel.Add(SettingsWidgets.CreateSlider("ui.esc_menu.label.effects", 0f, 1f,
                SettingsManager.SfxVolume,
                v => SettingsManager.SetSfxVolume(v)));
            panel.Add(SettingsWidgets.CreateSlider("ui.esc_menu.label.voice", 0f, 1f,
                SettingsManager.VoiceVolume,
                v => SettingsManager.SetVoiceVolume(v)));
            panel.Add(SettingsWidgets.CreateSlider("ui.esc_menu.label.ui", 0f, 1f,
                SettingsManager.UiVolume,
                v => SettingsManager.SetUiVolume(v)));

            return panel;
        }
    }
}
