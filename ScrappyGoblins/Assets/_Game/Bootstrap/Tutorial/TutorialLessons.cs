using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using ScrappyGoblins.Shared;

namespace ScrappyGoblins.Bootstrap.Tutorial
{
    public enum TutorialGoal { ReachMarker, HitDummy, DefeatDummy, OpenCrate, Craft }

    /// <summary>One step of the tutorial. <see cref="Stage"/> is the number saved in <see cref="TutorialProgressData"/>.</summary>
    public sealed class TutorialLesson
    {
        public int Stage { get; }
        public TutorialGoal Goal { get; }
        public string Title { get; }
        /// <summary>Keys are written as {Action}, {Move.negative} for one part, or {ItemSlot.shovel} for one item.</summary>
        public string Text { get; }
        public TutorialLesson(int stage, TutorialGoal goal, string title, string text)
        { Stage = stage; Goal = goal; Title = title; Text = text; }
    }

    /// <summary>
    /// The order of the tutorial and what each checkpoint stores (UI-006). A saved stage that is not listed goes on to
    /// the next lesson, so a lesson can be added without moving the saved numbers.
    /// </summary>
    public static class TutorialLessons
    {
        public static readonly IReadOnlyList<TutorialLesson> All = new[]
        {
            new TutorialLesson(0, TutorialGoal.ReachMarker, "MOVE AND JUMP",
                "Walk with {Move.negative} and {Move.positive}. Jump with {Jump}.\nClimb the steps to the arrow."),
            new TutorialLesson(1, TutorialGoal.HitDummy, "AIM AND FIRE",
                "Take the slingshot with {ItemSlot.slingshot} and point with the mouse.\nClick {Use} to charge, click again to fire. Hit the training goblin."),
            new TutorialLesson(2, TutorialGoal.ReachMarker, "DIG",
                "Take the shovel with {ItemSlot.shovel}, point at the earth wall and hold {Use}.\nDig through to the arrow."),
            new TutorialLesson(3, TutorialGoal.OpenCrate, "PICK UP",
                "Walk up to the supply crate and press {Interact} to open it.\nWhat it holds goes into your backpack ({Backpack})."),
            new TutorialLesson(4, TutorialGoal.Craft, "CRAFT",
                "Open the crafting book with {Crafting}.\nCraft a Glue Bomb from the Wood and Rubber you found."),
            new TutorialLesson(5, TutorialGoal.DefeatDummy, "FINISH THE TARGET",
                "Use any item to bring the training goblin down to 0 Health.\nToo far away? The hook on {ItemSlot.grapple-hook} pulls you to the ground you point at."),
        };

        private static readonly Regex Key = new Regex(@"\{([A-Za-z]+)(?:\.([a-z\-]+))?\}");

        /// <summary>The lesson to play from a save. A finished tutorial starts again from the beginning.</summary>
        public static int FirstIndex(TutorialProgressData saved)
        {
            if (saved == null || saved.Completed) return 0;
            for (int i = 0; i < All.Count; i++)
                if (All[i].Stage >= saved.CurrentStage) return i;
            return All.Count - 1;
        }

        public static bool CanContinue(TutorialProgressData saved) => saved != null && !saved.Completed && saved.CurrentStage > 0;

        /// <summary>Moves the checkpoint past a lesson. Playing a finished tutorial again changes nothing.</summary>
        public static bool Pass(TutorialProgressData saved, TutorialLesson lesson)
        {
            int next = Math.Min(lesson.Stage + 1, TutorialProgressData.MaxStage);
            if (saved.Completed || saved.CurrentStage >= next) return false;
            saved.CurrentStage = next;
            return true;
        }

        /// <summary>Replaces every key in a text; <paramref name="keyName"/> gets the action and its part, or null.</summary>
        public static string WithKeys(string text, Func<string, string, string> keyName)
            => Key.Replace(text, match => keyName(match.Groups[1].Value, match.Groups[2].Success ? match.Groups[2].Value : null));
    }
}
