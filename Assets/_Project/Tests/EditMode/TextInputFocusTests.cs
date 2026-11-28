using System.Reflection;
using Emberfront.Gameplay;
using NUnit.Framework;
using TMPro;
using UnityEngine;

namespace Emberfront.Tests.EditMode
{
    /// <summary>The shared "player is typing" check that every game hotkey path uses.</summary>
    public class TextInputFocusTests
    {
        GameObject _fieldGo;

        [SetUp]
        public void SetUp() => ResetStatics();

        [TearDown]
        public void TearDown()
        {
            if (_fieldGo != null) Object.DestroyImmediate(_fieldGo);
            ResetStatics();
        }

        static void ResetStatics() =>
            typeof(TextInputFocus).GetMethod("ResetStatics", BindingFlags.NonPublic | BindingFlags.Static).Invoke(null, null);

        static void SetFocused(TMP_InputField f, bool focused) =>
            typeof(TMP_InputField).GetField("m_AllowInput", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(f, focused);

        // EventSystem.current cannot be set in EditMode (the system never enables), so the field check is tested directly
        TMP_InputField MakeField()
        {
            _fieldGo = new GameObject("Field", typeof(RectTransform));
            return _fieldGo.AddComponent<TMP_InputField>();
        }

        [Test]
        public void NullOrPlainObject_IsNotATextField()
        {
            Assert.IsFalse(TextInputFocus.IsFocusedTextField(null));
            var go = new GameObject("Plain");
            try { Assert.IsFalse(TextInputFocus.IsFocusedTextField(go)); }
            finally { Object.DestroyImmediate(go); }
        }

        [Test]
        public void NoEventSystemAndNoMark_IsNotTyping()
        {
            Assert.IsFalse(TextInputFocus.IsTyping);
        }

        [Test]
        public void UnfocusedField_IsNotTyping()
        {
            var f = MakeField();
            SetFocused(f, false);
            Assert.IsFalse(TextInputFocus.IsFocusedTextField(_fieldGo));
        }

        [Test]
        public void FocusedField_IsTyping()
        {
            var f = MakeField();
            SetFocused(f, true);
            Assert.IsTrue(TextInputFocus.IsFocusedTextField(_fieldGo));
        }

        [Test]
        public void IdleUnfocusedField_IsReleased_AfterGrace()
        {
            var f = MakeField();
            SetFocused(f, false);
            Assert.IsFalse(TextInputFocus.ShouldReleaseIdleField(_fieldGo, 2), "fresh click: focus lands next LateUpdate");
            Assert.IsTrue(TextInputFocus.ShouldReleaseIdleField(_fieldGo, 3), "idle selected field would be re-focused by Esc");
        }

        [Test]
        public void FocusedOrNonField_IsNeverReleased()
        {
            var f = MakeField();
            SetFocused(f, true);
            Assert.IsFalse(TextInputFocus.ShouldReleaseIdleField(_fieldGo, 100));
            Assert.IsFalse(TextInputFocus.ShouldReleaseIdleField(null, 100));
            var go = new GameObject("Plain");
            try { Assert.IsFalse(TextInputFocus.ShouldReleaseIdleField(go, 100)); }
            finally { Object.DestroyImmediate(go); }
        }

        [Test]
        public void MarkTyping_CountsAsTypingThisFrame()
        {
            TextInputFocus.MarkTyping();
            Assert.IsTrue(TextInputFocus.IsTyping);
        }
    }
}
