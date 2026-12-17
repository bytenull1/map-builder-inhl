# Reference assemblies

Copy these DLLs from the Isolated Inhale Mono installation you are targeting.
Git ignores the DLLs. They are used for compilation.

Keep `Assembly-CSharp.dll` and the other game DLLs stock here. Builds generate the publicized
compile-only copy under `obj`; do not replace this reference with a publicized DLL.

From `BepInEx/core/`:

- `BepInEx.dll`
- `0Harmony.dll`

From the game data directory's `Managed/` folder:

- `Assembly-CSharp.dll`
- `FMODUnity.dll`
- `Newtonsoft.Json.dll`
- `UnityEngine.dll`
- `UnityEngine.AnimationModule.dll`
- `UnityEngine.CoreModule.dll`
- `UnityEngine.IMGUIModule.dll`
- `UnityEngine.ImageConversionModule.dll`
- `UnityEngine.PhysicsModule.dll`
- `UnityEngine.ScriptingModule.dll`
- `UnityEngine.TextRenderingModule.dll`
- `UnityEngine.UIModule.dll`
- `UnityEngine.UI.dll`
- `Unity.InputSystem.dll`
- `Unity.RenderPipelines.Universal.Runtime.dll`
- `Unity.TextMeshPro.dll`
