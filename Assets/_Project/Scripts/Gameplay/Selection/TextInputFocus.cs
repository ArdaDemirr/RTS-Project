using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Emberfront.Gameplay
{
    /// <summary>
    /// One shared answer to "is the player typing into a text field?". Every game hotkey checks it, so letters
    /// typed into the AI panel, chat or a menu field never start placement, pan the camera or fire commands.
    /// </summary>
    public static class TextInputFocus
    {
        static int s_lastTypingFrame = -10;

        /// <summary>
        /// True while the EventSystem's selected object is a focused text field, and for one frame after
        /// (so the Enter/Esc that ends the edit is not also read as a game hotkey).
        /// </summary>
        public static bool IsTyping
        {
            get
            {
                var es = EventSystem.current;
                if (IsFocusedTextField(es != null ? es.currentSelectedGameObject : null))
                {
                    MarkTyping();
                    return true;
                }
                return Time.frameCount - s_lastTypingFrame <= 1;
            }
        }

        /// <summary>Panels that track their own field focus call this each frame the field is focused.</summary>
        public static void MarkTyping() => s_lastTypingFrame = Time.frameCount;

        /// <summary>True when the object carries a focused TMP or legacy input field.</summary>
        public static bool IsFocusedTextField(GameObject go)
        {
            if (go == null) return false;
            var tmp = go.GetComponent<TMP_InputField>();
            if (tmp != null && tmp.isFocused) return true;
            var legacy = go.GetComponent<InputField>();
            return legacy != null && legacy.isFocused;
        }

        /// <summary>
        /// A TMP field stays the EventSystem's selected object after it loses focus, and its OnCancel/OnSubmit
        /// RE-ACTIVATE an unfocused field: Esc (UI Cancel) meant for a building ghost re-focused the AI box.
        /// True when <paramref name="selected"/> is such an idle text field, unfocused for more than 2 frames
        /// (the grace keeps a fresh click, which focuses on the next LateUpdate, from being undone).
        /// </summary>
        public static bool ShouldReleaseIdleField(GameObject selected, int idleFrames)
        {
            if (selected == null || idleFrames <= 2) return false;
            bool isField = selected.GetComponent<TMP_InputField>() != null || selected.GetComponent<InputField>() != null;
            return isField && !IsFocusedTextField(selected);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => s_lastTypingFrame = -10;
    }
}
