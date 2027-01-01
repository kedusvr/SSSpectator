using BeatSaberMarkupLanguage.Util;
using IPA;
using UnityEngine;
using IPALogger = IPA.Logging.Logger;

namespace SSSpectator {
    [Plugin(RuntimeOptions.SingleStartInit)]
    public class Plugin {
        public const string Version = "0.7.1";
        internal static IPALogger Log;

        [Init]
        public Plugin(IPALogger logger) { Log = logger; }

        [OnStart]
        public void OnStart() {
            var host = new GameObject("SSSpectator");
            Object.DontDestroyOnLoad(host);
            var spectator = host.AddComponent<Spectator>();
            MainMenuAwaiter.MainMenuInitializing += () => {
                spectator.CloseChat(); // ゲームの再読み込み後は作り直す
                Menu.Register(spectator);
            };
        }

        [OnExit]
        public void OnExit() { }
    }
}
