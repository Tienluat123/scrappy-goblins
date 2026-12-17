using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using ScrappyGoblins.Bootstrap.Tutorial;
using ScrappyGoblins.Shared;

namespace ScrappyGoblins.Tests.EditMode.UI006
{
    public sealed class TutorialLessonTests
    {
        [Test]
        public void LessonsRunInStageOrderInsideTheSavedRange()
        {
            int[] stages = TutorialLessons.All.Select(lesson => lesson.Stage).ToArray();
            CollectionAssert.IsOrdered(stages);
            CollectionAssert.AllItemsAreUnique(stages);
            Assert.AreEqual(0, stages.First());
            Assert.AreEqual(TutorialProgressData.MaxStage, stages.Last());
        }

        [TestCase(0, 0)]
        [TestCase(1, 1)]
        [TestCase(2, 2)]
        [TestCase(3, 5)] // No pickup lesson yet (#47): the next one that can be played.
        [TestCase(4, 5)]
        [TestCase(5, 5)]
        public void ASavedCheckpointContinuesAtTheNextPlayableLesson(int saved, int stage)
        {
            var progress = new TutorialProgressData { CurrentStage = saved };
            Assert.AreEqual(stage, TutorialLessons.All[TutorialLessons.FirstIndex(progress)].Stage);
            Assert.AreEqual(saved > 0, TutorialLessons.CanContinue(progress));
        }

        [Test]
        public void PassingALessonMovesTheCheckpointForwardOnly()
        {
            var progress = TutorialProgressData.CreateDefault();
            Assert.IsTrue(TutorialLessons.Pass(progress, TutorialLessons.All[0]));
            Assert.AreEqual(1, progress.CurrentStage);
            Assert.IsFalse(TutorialLessons.Pass(progress, TutorialLessons.All[0]), "The same checkpoint is not saved twice.");
            progress.CurrentStage = 5;
            Assert.IsFalse(TutorialLessons.Pass(progress, TutorialLessons.All[1]));
            Assert.AreEqual(5, progress.CurrentStage);
        }

        [Test]
        public void AFinishedTutorialReplaysFromTheStartAndStaysFinished()
        {
            var progress = new TutorialProgressData { CurrentStage = 5, Completed = true };
            Assert.AreEqual(0, TutorialLessons.FirstIndex(progress));
            Assert.IsFalse(TutorialLessons.CanContinue(progress));
            Assert.IsFalse(TutorialLessons.Pass(progress, TutorialLessons.All[0]));
            Assert.AreEqual(5, progress.CurrentStage);
        }

        [Test]
        public void KeysAreReadByActionAndPart()
        {
            var asked = new List<string>();
            string text = TutorialLessons.WithKeys("{Move.negative} {Jump} {ItemSlot.scrap-bomb}",
                (action, part) => { asked.Add($"{action}/{part}"); return "K"; });
            Assert.AreEqual("K K K", text);
            CollectionAssert.AreEqual(new[] { "Move/negative", "Jump/", "ItemSlot/scrap-bomb" }, asked);
        }
    }
}
