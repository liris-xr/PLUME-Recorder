using System;
using PLUME.Core.Hooks;
using UnityEngine;
using UnityEngine.Scripting;
using Object = UnityEngine.Object;

namespace PLUME.Base.Hooks
{
    /// <summary>Meshes created at runtime and changes of mesh data.</summary>
    [Preserve]
    public class MeshHooks : IRegisterHooksCallback
    {
        public delegate void OnCreatedDelegate(Mesh mesh, Mesh source);

        public delegate void OnChangedDelegate(Mesh mesh);

        // The source is the mesh it was copied from, if any.
        public static event OnCreatedDelegate OnCreated = delegate { };
        public static event OnChangedDelegate OnChanged = delegate { };

        // Raised before the CPU copy of the mesh data is released, the last moment it can be read.
        public static event OnChangedDelegate OnBecomingUnreadable = delegate { };

        // A mesh copied into a canvas renderer, e.g. UGUI's shared mesh refilled by every graphic rebuild.
        public static event OnChangedDelegate OnSetToCanvasRenderer = delegate { };

        public void RegisterHooks(HooksRegistry hooksRegistry)
        {
            hooksRegistry.RegisterHook(typeof(MeshHooks).GetMethod(nameof(CreateAndNotify)),
                typeof(Mesh).GetConstructor(Type.EmptyTypes));
            hooksRegistry.RegisterHook(typeof(MeshHooks).GetMethod(nameof(UploadMeshDataAndNotify)),
                typeof(Mesh).GetMethod(nameof(Mesh.UploadMeshData), new[] { typeof(bool) }));
            hooksRegistry.RegisterHook(typeof(MeshHooks).GetMethod(nameof(SetCanvasRendererMeshAndNotify)),
                typeof(CanvasRenderer).GetMethod(nameof(CanvasRenderer.SetMesh), new[] { typeof(Mesh) }));

            // Setters, and the methods changing the data. Generic ones (e.g. SetVertexBufferData) are not notified.
            hooksRegistry.RegisterChangeNotifications("UnityEngine.Mesh",
                typeof(MeshHooks).GetMethod(nameof(NotifyChanged)), nameof(Mesh.Clear), nameof(Mesh.SetVertices),
                nameof(Mesh.SetNormals), nameof(Mesh.SetTangents), nameof(Mesh.SetColors), nameof(Mesh.SetUVs),
                nameof(Mesh.SetTriangles), nameof(Mesh.SetIndices), nameof(Mesh.SetSubMesh),
                nameof(Mesh.SetSubMeshes), nameof(Mesh.RecalculateBounds), nameof(Mesh.RecalculateNormals),
                nameof(Mesh.RecalculateTangents), nameof(Mesh.CombineMeshes), nameof(Mesh.Optimize),
                nameof(Mesh.OptimizeIndexBuffers), nameof(Mesh.OptimizeReorderVertexBuffer),
                nameof(Mesh.MarkModified));
        }

        internal static void NotifyCreated(Mesh mesh, Mesh source)
        {
            try
            {
                OnCreated(mesh, source);
            }
            catch (Exception e)
            {
                HookErrors.Report($"{nameof(MeshHooks)}.{nameof(OnCreated)}",
                    "Failed to record a mesh creation. The application is not affected.", e);
            }
        }

        public static void NotifyChanged(Object obj)
        {
            try
            {
                OnChanged((Mesh)obj);
            }
            catch (Exception e)
            {
                HookErrors.Report($"{nameof(MeshHooks)}.{nameof(OnChanged)}",
                    "Failed to record a mesh change. The application is not affected.", e);
            }
        }

        public static void UploadMeshDataAndNotify(Mesh mesh, bool markNoLongerReadable)
        {
            if (markNoLongerReadable && mesh != null && mesh.isReadable)
            {
                try
                {
                    OnBecomingUnreadable(mesh);
                }
                catch (Exception e)
                {
                    HookErrors.Report($"{nameof(MeshHooks)}.{nameof(OnBecomingUnreadable)}",
                        "Failed to record a mesh before its upload. The application is not affected.", e);
                }
            }

            mesh.UploadMeshData(markNoLongerReadable);
        }

        public static void SetCanvasRendererMeshAndNotify(CanvasRenderer canvasRenderer, Mesh mesh)
        {
            canvasRenderer.SetMesh(mesh);

            if (mesh == null)
                return;

            try
            {
                OnSetToCanvasRenderer(mesh);
            }
            catch (Exception e)
            {
                HookErrors.Report($"{nameof(MeshHooks)}.{nameof(OnSetToCanvasRenderer)}",
                    "Failed to record a canvas mesh. The application is not affected.", e);
            }
        }

        public static Mesh CreateAndNotify()
        {
            var mesh = new Mesh();
            NotifyCreated(mesh, null);
            return mesh;
        }
    }
}
