using Team5.Rebuild.Presentation.LegacyUI;
using Team5.Rebuild.Session;
using Team5.Rebuild.Simulation;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;

namespace Team5.Rebuild.Presentation
{
    // Recording-only close-up of the production preparation grid and its actual drag/drop model.
    // No campaign wallet, stage flow, or combat simulation is created here.
    [DisallowMultipleComponent]
    public sealed class RecordingFormationBoard : MonoBehaviour
    {
        private void Start()
        {
            if (EventSystem.current == null)
            {
                var events = new GameObject("Formation Event System",typeof(EventSystem),typeof(InputSystemUIInputModule));
                events.GetComponent<InputSystemUIInputModule>().AssignDefaultActions();
            }
            var host=new GameObject("Recording formation canvas",typeof(RectTransform));
            LegacyUiKit.CreateCanvas(host,10,new Vector2(1280,720),1);
            var root=(RectTransform)host.transform;
            LegacyUiKit.CreateBackdrop(root);
            var panel=LegacyUiKit.CreateImage(root,"Squad card",Vector2.zero,new Vector2(590,650),LegacyUiKit.CardColor,24);
            LegacyUiKit.Panel(panel);
            LegacyUiKit.CreateText(panel.transform,"Title","SQUAD",new Vector2(0,273),new Vector2(480,54),42,LegacyUiKit.Ink,FontStyles.Bold);
            var roles=new[]{UnitRole.Captain,UnitRole.Tank,UnitRole.Attack,UnitRole.Heal,UnitRole.Sniper};
            var slots=new[]{4,7,8,1,0};
            var members=new MemberSpawnDefinition[roles.Length];
            for(int i=0;i<roles.Length;i++) members[i]=new MemberSpawnDefinition(i+1,slots[i],SquadCombatRules.Create(roles[i]));
            var prep=new SquadPreparation(members);
            for(int i=0;i<roles.Length;i++) prep.TryAssign(i+1,slots[i]);
            // Real grid handles swapping, empty cells, drag ghosts and input events.
            var dragLayer=LegacyUiKit.CreateRect(root,"Drag overlay",Vector2.zero,new Vector2(590,650));
            dragLayer.localScale=Vector3.one*1.85f;
            var grid=LegacyFormationGrid.CreateForPreparation(panel.transform,dragLayer,prep);
            grid.transform.localScale=Vector3.one*1.85f;
            // The scaled drag overlay keeps the production drag ghost the same size as the cells.
            // A large grid remains centered for a 1:1 crop.
            LegacyUiKit.CreateText(panel.transform,"Guide","DRAG TO REPOSITION",new Vector2(0,-279),new Vector2(520,36),23,LegacyUiKit.InkMuted,FontStyles.Bold);
            var hint=grid.transform.Find("Hint"); if(hint!=null) hint.gameObject.SetActive(false);
        }
    }
}
