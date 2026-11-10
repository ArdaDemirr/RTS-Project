using UnityEngine;

namespace Emberfront.Gameplay
{
    public enum WorkerTool
    {
        None,
        Hammer,
        Axe,
        Pickaxe
    }

    /// <summary>
    /// Controls the active tool attached to the Worker's hand (Axe for wood, Pickaxe for mining, Hammer for building).
    /// </summary>
    [DisallowMultipleComponent]
    public class WorkerToolVisuals : MonoBehaviour
    {
        [Header("Tools")]
        [SerializeField] private GameObject hammerObj;
        [SerializeField] private GameObject axeObj;
        [SerializeField] private GameObject pickaxeObj;

        private WorkerTool _currentTool = WorkerTool.None;
        public WorkerTool CurrentTool => _currentTool;

        public void Initialize(GameObject hammer, GameObject axe, GameObject pickaxe)
        {
            hammerObj = hammer;
            axeObj = axe;
            pickaxeObj = pickaxe;
            SetTool(WorkerTool.None);
        }

        public void SetTool(WorkerTool tool)
        {
            _currentTool = tool;
            if (hammerObj != null) hammerObj.SetActive(tool == WorkerTool.Hammer);
            if (axeObj != null) axeObj.SetActive(tool == WorkerTool.Axe);
            if (pickaxeObj != null) pickaxeObj.SetActive(tool == WorkerTool.Pickaxe);
        }

        private void Awake()
        {
            ResolveTools();
            SetTool(WorkerTool.None);
        }

        public void ResolveTools()
        {
            if (hammerObj == null)
            {
                var t = transform.Find("Visual/GreenSoldier/Hips/Spine01/Spine02/Spine03/Shoulder_R/Arm_R/ForeArm_R/Hand_R/Tool_Hammer");
                if (t != null) hammerObj = t.gameObject;
            }
            if (axeObj == null)
            {
                var t = transform.Find("Visual/GreenSoldier/Hips/Spine01/Spine02/Spine03/Shoulder_R/Arm_R/ForeArm_R/Hand_R/Tool_Axe");
                if (t != null) axeObj = t.gameObject;
            }
            if (pickaxeObj == null)
            {
                var t = transform.Find("Visual/GreenSoldier/Hips/Spine01/Spine02/Spine03/Shoulder_R/Arm_R/ForeArm_R/Hand_R/Tool_Pickaxe");
                if (t != null) pickaxeObj = t.gameObject;
            }
        }
    }
}
