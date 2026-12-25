using NUnit.Framework;
using Unascended.Magic;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Unascended.Tests
{
    /// <summary>
    /// Checks the baseline controls file (Step 2, slice 1). Uses the Input System's own test helper
    /// (InputTestFixture), which swaps in a clean, fake input setup for each test and restores the
    /// real one afterwards, so a simulated mouse can "scroll" without anyone touching the hardware.
    /// </summary>
    public class BaselineControlsTests : InputTestFixture
    {
        private const string ControlsPath = "Assets/_Project/Core/BaselineControls.inputactions";

        private static InputActionAsset LoadControls()
        {
            var asset = AssetDatabase.LoadAssetAtPath<InputActionAsset>(ControlsPath);
            Assert.IsNotNull(asset, "Could not load " + ControlsPath);
            return asset;
        }

        [Test]
        public void PowerIsOnTheScrollWheelAndCastOnLeftClick()
        {
            InputActionMap map = LoadControls().FindActionMap(BaselineCaster.ActionMapName, throwIfNotFound: true);

            InputAction powerAction = map.FindAction(BaselineCaster.PowerActionName, throwIfNotFound: true);
            Assert.AreEqual(1, powerAction.bindings.Count, "Power bindings");
            Assert.AreEqual("<Mouse>/scroll/y", powerAction.bindings[0].path);

            InputAction castAction = map.FindAction("Cast", throwIfNotFound: true);
            Assert.AreEqual(InputActionType.Button, castAction.type);
            Assert.AreEqual(1, castAction.bindings.Count, "Cast bindings");
            Assert.AreEqual("<Mouse>/leftButton", castAction.bindings[0].path);
        }

        [TestCase(BaselineCaster.MasteryDownActionName, "<Keyboard>/leftBracket")]
        [TestCase(BaselineCaster.MasteryUpActionName, "<Keyboard>/rightBracket")]
        [TestCase(BaselineCaster.RefillFluxActionName, "<Keyboard>/r")]
        [TestCase(BaselineCaster.CutBaseActionName, "<Keyboard>/b")]
        [TestCase(BaselineCaster.SaveActionName, "<Keyboard>/k")]
        [TestCase(BaselineCaster.LoadActionName, "<Keyboard>/l")]
        public void DebugKeysAreBound(string actionName, string path)
        {
            InputAction action = LoadControls().FindActionMap(BaselineCaster.ActionMapName, throwIfNotFound: true)
                .FindAction(actionName, throwIfNotFound: true);
            Assert.AreEqual(InputActionType.Button, action.type);
            Assert.AreEqual(1, action.bindings.Count, actionName + " bindings");
            Assert.AreEqual(path, action.bindings[0].path);
        }

        [Test]
        public void AimIsOnTheMousePosition()
        {
            InputAction action = LoadControls().FindActionMap(BaselineCaster.ActionMapName, throwIfNotFound: true)
                .FindAction(BaselineCaster.AimActionName, throwIfNotFound: true);
            Assert.AreEqual(InputActionType.Value, action.type);
            Assert.AreEqual("Vector2", action.expectedControlType);
            Assert.AreEqual(1, action.bindings.Count, "Aim bindings");
            Assert.AreEqual("<Mouse>/position", action.bindings[0].path);
        }

        [Test]
        public void MovingAFakeMouseMovesTheAim()
        {
            Mouse mouse = InputSystem.AddDevice<Mouse>();
            InputActionAsset controls = Object.Instantiate(LoadControls());
            try
            {
                InputAction aim = controls.FindActionMap(BaselineCaster.ActionMapName, throwIfNotFound: true)
                    .FindAction(BaselineCaster.AimActionName, throwIfNotFound: true);
                aim.Enable();

                Set(mouse.position, new Vector2(640f, 360f));
                Assert.AreEqual(new Vector2(640f, 360f), aim.ReadValue<Vector2>());
                Set(mouse.position, new Vector2(10f, 700f));
                Assert.AreEqual(new Vector2(10f, 700f), aim.ReadValue<Vector2>());
            }
            finally
            {
                Object.DestroyImmediate(controls);
            }
        }

        [Test]
        public void PressingFakeKeysAndClickingTriggersTheActions()
        {
            Keyboard keyboard = InputSystem.AddDevice<Keyboard>();
            Mouse mouse = InputSystem.AddDevice<Mouse>();
            InputActionAsset controls = Object.Instantiate(LoadControls());
            try
            {
                InputActionMap map = controls.FindActionMap(BaselineCaster.ActionMapName, throwIfNotFound: true);
                map.Enable();

                Press(keyboard.rightBracketKey);
                Assert.IsTrue(map.FindAction(BaselineCaster.MasteryUpActionName).WasPressedThisFrame(), "] -> MasteryUp");
                Assert.IsFalse(map.FindAction(BaselineCaster.MasteryDownActionName).WasPressedThisFrame(), "] is not MasteryDown");

                Press(keyboard.leftBracketKey);
                Assert.IsTrue(map.FindAction(BaselineCaster.MasteryDownActionName).WasPressedThisFrame(), "[ -> MasteryDown");

                Press(keyboard.rKey);
                Assert.IsTrue(map.FindAction(BaselineCaster.RefillFluxActionName).WasPressedThisFrame(), "R -> RefillFlux");

                Press(keyboard.bKey);
                Assert.IsTrue(map.FindAction(BaselineCaster.CutBaseActionName).WasPressedThisFrame(), "B -> CutBase");

                Press(mouse.leftButton);
                Assert.IsTrue(map.FindAction(BaselineCaster.CastActionName).WasPressedThisFrame(), "Left click -> Cast");
            }
            finally
            {
                Object.DestroyImmediate(controls);
            }
        }

        [TestCase(1f, 1, 0.05f)]
        [TestCase(-1f, 0, 0f)]   // already at 0, cannot go lower
        [TestCase(3f, 3, 0.15f)] // several clicks in one frame
        public void ScrollingAFakeMouseMovesPower(float wheel, int expectedNotches, float expectedPower)
        {
            Mouse mouse = InputSystem.AddDevice<Mouse>();
            // A copy, so enabling actions here never touches the real file.
            InputActionAsset controls = Object.Instantiate(LoadControls());
            try
            {
                InputAction powerAction = controls.FindActionMap(BaselineCaster.ActionMapName, throwIfNotFound: true)
                    .FindAction(BaselineCaster.PowerActionName, throwIfNotFound: true);
                powerAction.Enable();

                var selector = new PowerSelector(0.05f, 1f);
                Set(mouse.scroll, new Vector2(0f, wheel));

                Assert.AreEqual(wheel, powerAction.ReadValue<float>(), 1e-6f, "Action reads the wheel");
                Assert.AreEqual(expectedNotches, selector.AddScroll(powerAction.ReadValue<float>()));
                Assert.AreEqual(expectedPower, selector.Power, 1e-6f);
            }
            finally
            {
                Object.DestroyImmediate(controls);
            }
        }
    }
}
