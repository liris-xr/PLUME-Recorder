#if PARTICLE_SYSTEM_ENABLED
using System;
using PLUME.Core.Hooks;
using UnityEngine;
using UnityEngine.Scripting;

namespace PLUME.Base.Hooks
{
    /// <summary>
    /// Particle system calls that a player cannot infer from the system's state: clearing, emitting and simulating.
    /// Playing, pausing and stopping are detected from the state, as systems also start on their own (play on awake).
    /// </summary>
    [Preserve]
    public class ParticleSystemHooks : IRegisterHooksCallback
    {
        public delegate void OnClearedDelegate(ParticleSystem system, bool withChildren);

        public delegate void OnEmittedDelegate(ParticleSystem system, int count);

        public delegate void OnSimulatedDelegate(ParticleSystem system, float time, bool withChildren, bool restart,
            bool fixedTimeStep);

        public static event OnClearedDelegate OnCleared = delegate { };
        public static event OnEmittedDelegate OnEmitted = delegate { };
        public static event OnSimulatedDelegate OnSimulated = delegate { };

        public void RegisterHooks(HooksRegistry hooksRegistry)
        {
            Register(hooksRegistry, nameof(StopAndNotify), nameof(ParticleSystem.Stop),
                typeof(bool), typeof(ParticleSystemStopBehavior));
            Register(hooksRegistry, nameof(ClearAndNotify), nameof(ParticleSystem.Clear));
            Register(hooksRegistry, nameof(ClearAndNotify), nameof(ParticleSystem.Clear), typeof(bool));
            Register(hooksRegistry, nameof(EmitAndNotify), nameof(ParticleSystem.Emit), typeof(int));
            Register(hooksRegistry, nameof(EmitAndNotify), nameof(ParticleSystem.Emit),
                typeof(ParticleSystem.EmitParams), typeof(int));
            Register(hooksRegistry, nameof(SimulateAndNotify), nameof(ParticleSystem.Simulate), typeof(float));
            Register(hooksRegistry, nameof(SimulateAndNotify), nameof(ParticleSystem.Simulate), typeof(float),
                typeof(bool));
            Register(hooksRegistry, nameof(SimulateAndNotify), nameof(ParticleSystem.Simulate), typeof(float),
                typeof(bool), typeof(bool));
            Register(hooksRegistry, nameof(SimulateAndNotify), nameof(ParticleSystem.Simulate), typeof(float),
                typeof(bool), typeof(bool), typeof(bool));
        }

        private static void Register(HooksRegistry hooksRegistry, string hookName, string targetName,
            params Type[] parameters)
        {
            var hookParameters = new Type[parameters.Length + 1];
            hookParameters[0] = typeof(ParticleSystem);
            parameters.CopyTo(hookParameters, 1);

            hooksRegistry.RegisterHook(typeof(ParticleSystemHooks).GetMethod(hookName, hookParameters),
                typeof(ParticleSystem).GetMethod(targetName, parameters));
        }

        internal static void NotifyCleared(ParticleSystem system, bool withChildren)
        {
            try
            {
                OnCleared(system, withChildren);
            }
            catch (Exception e)
            {
                HookErrors.Report($"{nameof(ParticleSystemHooks)}.{nameof(OnCleared)}",
                    "Failed to record a particle system call. The application is not affected.", e);
            }
        }

        private static void NotifyEmitted(ParticleSystem system, int count)
        {
            try
            {
                OnEmitted(system, count);
            }
            catch (Exception e)
            {
                HookErrors.Report($"{nameof(ParticleSystemHooks)}.{nameof(OnEmitted)}",
                    "Failed to record a particle system call. The application is not affected.", e);
            }
        }

        private static void NotifySimulated(ParticleSystem system, float time, bool withChildren, bool restart,
            bool fixedTimeStep)
        {
            try
            {
                OnSimulated(system, time, withChildren, restart, fixedTimeStep);
            }
            catch (Exception e)
            {
                HookErrors.Report($"{nameof(ParticleSystemHooks)}.{nameof(OnSimulated)}",
                    "Failed to record a particle system call. The application is not affected.", e);
            }
        }

        public static void StopAndNotify(ParticleSystem system, bool withChildren, ParticleSystemStopBehavior behavior)
        {
            system.Stop(withChildren, behavior);

            if (behavior == ParticleSystemStopBehavior.StopEmittingAndClear)
                NotifyCleared(system, withChildren);
        }

        public static void ClearAndNotify(ParticleSystem system)
        {
            system.Clear();
            NotifyCleared(system, true);
        }

        public static void ClearAndNotify(ParticleSystem system, bool withChildren)
        {
            system.Clear(withChildren);
            NotifyCleared(system, withChildren);
        }

        public static void EmitAndNotify(ParticleSystem system, int count)
        {
            system.Emit(count);
            NotifyEmitted(system, count);
        }

        // The emit parameters are not recorded: the particles are emitted with the system's settings.
        public static void EmitAndNotify(ParticleSystem system, ParticleSystem.EmitParams emitParams, int count)
        {
            system.Emit(emitParams, count);
            NotifyEmitted(system, count);
        }

        public static void SimulateAndNotify(ParticleSystem system, float time)
        {
            system.Simulate(time);
            NotifySimulated(system, time, true, true, true);
        }

        public static void SimulateAndNotify(ParticleSystem system, float time, bool withChildren)
        {
            system.Simulate(time, withChildren);
            NotifySimulated(system, time, withChildren, true, true);
        }

        public static void SimulateAndNotify(ParticleSystem system, float time, bool withChildren, bool restart)
        {
            system.Simulate(time, withChildren, restart);
            NotifySimulated(system, time, withChildren, restart, true);
        }

        public static void SimulateAndNotify(ParticleSystem system, float time, bool withChildren, bool restart,
            bool fixedTimeStep)
        {
            system.Simulate(time, withChildren, restart, fixedTimeStep);
            NotifySimulated(system, time, withChildren, restart, fixedTimeStep);
        }
    }
}
#endif
