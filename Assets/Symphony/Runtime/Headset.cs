using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.XR;
using UnityEngine.XR.Management;

namespace SymphonyVR.Runtime
{
    /// <summary>
    /// Подключение шлема. На Quest XR запускается сам, на Windows — только с ключом -vr, чтобы обычный запуск
    /// не открывал программы шлема.
    /// </summary>
    public static class Headset
    {
        private static XRManagerSettings Manager => XRGeneralSettings.Instance == null ? null : XRGeneralSettings.Instance.Manager;
        private static bool floor;

        /// <summary>
        /// Игра идёт в шлеме. Экран шлема включается через несколько кадров после старта, поэтому смотреть только
        /// на него нельзя: меню построилось бы плоским и в шлеме его не было бы видно.
        /// </summary>
        public static bool Active => XRSettings.isDeviceActive || (Manager != null && Manager.activeLoader != null);
        public static bool Asked => Array.IndexOf(Environment.GetCommandLineArgs(), "-vr") >= 0;
        /// <summary>Откуда отсчитывается высота; попадает в отчёт проверки.</summary>
        public static string Origin { get; private set; } = "не задана";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void StartOnComputer()
        {
            floor = false;
            if (Application.isEditor || Application.isMobilePlatform || !Asked || Manager == null) return;
            Manager.InitializeLoaderSync();
            if (Manager.activeLoader == null) { Debug.LogWarning("Шлем не найден: игра идёт на экране."); return; }
            Manager.StartSubsystems();
            Application.quitting += Stop;
        }

        private static void Stop()
        {
            if (Manager == null || Manager.activeLoader == null) return;
            Manager.StopSubsystems();
            Manager.DeinitializeLoader();
        }

        /// <summary>Просит шлем отсчитывать высоту от пола. До начала сеанса он отвечает отказом, поэтому просьба повторяется.</summary>
        public static void KeepFloor()
        {
            if (floor) return;
            var inputs = new List<XRInputSubsystem>();
            SubsystemManager.GetSubsystems(inputs);
            foreach (XRInputSubsystem input in inputs.Where(i => i.running))
            {
                floor = input.TrySetTrackingOriginMode(TrackingOriginModeFlags.Floor) || input.GetTrackingOriginMode() == TrackingOriginModeFlags.Floor;
                Origin = input.GetTrackingOriginMode().ToString();
            }
        }
    }
}
