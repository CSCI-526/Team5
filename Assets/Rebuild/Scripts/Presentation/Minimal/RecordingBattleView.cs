using Team5.Rebuild.Session;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Team5.Rebuild.Presentation
{
    // Only installed on the eight recording battles. Do not hide or alter the real trap VFX.
    [DisallowMultipleComponent, DefaultExecutionOrder(1000)]
    public sealed class RecordingBattleView : MonoBehaviour
    {
        private BattleSession session;
        private Canvas hintCanvas;
        private bool searched;
        private void Start() { session=GetComponent<BattleSession>(); }
        private void LateUpdate()
        {
            // MinionField creates first-encounter hints on stage 3, even with no minions.
            // Hide its overlay for clean video; preserve the component and all combat behavior.
            if(!searched)
            {
                searched=true;
                foreach(var root in gameObject.scene.GetRootGameObjects())
                    foreach(var canvas in root.GetComponentsInChildren<Canvas>(true))
                        if(canvas.gameObject.name=="Minion Hint") { hintCanvas=canvas; break; }
            }
            if(hintCanvas!=null) hintCanvas.enabled=false;
            if(session!=null && Keyboard.current!=null && Keyboard.current.f8Key.wasPressedThisFrame)
            {
                session.SetPlaybackSpeed(1);
                session.StartBattle();
            }
        }
    }
}
