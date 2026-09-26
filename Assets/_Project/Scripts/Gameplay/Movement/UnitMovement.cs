using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;

namespace Emberfront.Gameplay
{
    public class UnitMovement : MonoBehaviour
    {
        // kamera ve navmesh'e referans
        Camera cam;
        NavMeshAgent agent;
        public LayerMask ground;

        private void Start()
        {
            cam = Camera.main;
            agent = GetComponent<NavMeshAgent>(); // GameObject componentleri içinden navmeshagentı return ediyoruz
        }

        private void Update()
        {
            // Fare bağlı mı kontrolü (null-check)
            if (Mouse.current == null) return;

            // sağ tık ile kameradan ray atıyoruz
            if (Mouse.current.rightButton.wasPressedThisFrame)
            {
                RaycastHit hit; // raycastin hitlediği şey
                Ray ray = cam.ScreenPointToRay(Mouse.current.position.ReadValue()); // mouse positiona göre ışın atıyoruz

                // eğer atılan rayin vurduğu şey ground layerında ise
                if (Physics.Raycast(ray, out hit, Mathf.Infinity, ground))
                {
                    agent.SetDestination(hit.point); // agentın hedef noktası olarak hit pointi set ediyoruz
                }
            }
        }
    }
}