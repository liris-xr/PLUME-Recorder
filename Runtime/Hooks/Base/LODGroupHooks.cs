using System;
using PLUME.Core.Hooks;
using UnityEngine;
using UnityEngine.Scripting;

namespace PLUME.Base.Hooks
{
    [Preserve]
    public class LODGroupHooks : IRegisterHooksCallback
    {
        public delegate void OnLODsChangedDelegate(LODGroup lodGroup);

        public static event OnLODsChangedDelegate OnLODsChanged = delegate { };

        public void RegisterHooks(HooksRegistry hooksRegistry)
        {
            hooksRegistry.RegisterHook(typeof(LODGroupHooks).GetMethod(nameof(SetLODsAndNotify)),
                typeof(LODGroup).GetMethod(nameof(LODGroup.SetLODs), new[] { typeof(LOD[]) }));
        }

        private static void NotifyLODsChanged(LODGroup lodGroup)
        {
            try
            {
                OnLODsChanged(lodGroup);
            }
            catch (Exception e)
            {
                HookErrors.Report($"{nameof(LODGroupHooks)}.{nameof(OnLODsChanged)}",
                    "Failed to record a LOD group change. The application is not affected.", e);
            }
        }

        public static void SetLODsAndNotify(LODGroup lodGroup, LOD[] lods)
        {
            lodGroup.SetLODs(lods);
            NotifyLODsChanged(lodGroup);
        }
    }
}
