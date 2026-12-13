using System.Linq;
using NUnit.Framework;
using ScrappyGoblins.Gameplay;
using ScrappyGoblins.Gameplay.Characters;
using ScrappyGoblins.Gameplay.Energy;
using ScrappyGoblins.Shared;
using static ScrappyGoblins.Tests.EditMode.GameplayTestKit;

namespace ScrappyGoblins.Tests.EditMode
{
    public sealed class EnergyHealthTests
    {
        private const ulong Actor = 7;
        private GameplayContext _context;
        private EventRecorder _events;

        [SetUp]
        public void SetUp()
        {
            _context = new GameplayContext(MatchId, new Authorization(), new Clock());
            _events = new EventRecorder(_context.Events);
        }

        [Test]
        public void EnergyStartsAtMaxAndSpendsFractionally()
        {
            var energy = new EnergyService(_context, Energy());
            energy.Register(Actor);
            Assert.That(energy.Read(Actor).CurrentEnergy.Value, Is.EqualTo(100));

            var result = energy.Apply(Trusted(), EnergyChange.Spend(Actor, new EnergyAmount(0.1)));
            _context.Events.Commit();

            Assert.That(result.IsSuccess);
            Assert.That(result.Value.CurrentEnergy.Value, Is.EqualTo(99.9).Within(1e-9));
            var changed = (EnergyChangedEvent)_events.Events.Single();
            Assert.That(changed.Previous.Value, Is.EqualTo(100));
            Assert.That(changed.MatchRevision, Is.EqualTo(1));
        }

        [Test]
        public void InsufficientEnergyChangesNothing()
        {
            var energy = new EnergyService(_context, Energy());
            energy.Register(Actor);
            energy.Apply(Trusted(), EnergyChange.Spend(Actor, new EnergyAmount(95)));

            var result = energy.Apply(Trusted(), EnergyChange.Spend(Actor, new EnergyAmount(8)));

            Assert.That(result.Error, Is.EqualTo(ActionError.InsufficientEnergy));
            Assert.That(energy.Read(Actor).CurrentEnergy.Value, Is.EqualTo(5));
        }

        [Test]
        public void ResetRefillsOncePerTurnId()
        {
            var energy = new EnergyService(_context, Energy());
            energy.Register(Actor);
            energy.Apply(Trusted(), EnergyChange.Spend(Actor, new EnergyAmount(60)));
            energy.Apply(Trusted(), EnergyChange.Reset(Actor, 2));
            energy.Apply(Trusted(), EnergyChange.Spend(Actor, new EnergyAmount(30)));

            energy.Apply(Trusted(), EnergyChange.Reset(Actor, 2));

            Assert.That(energy.Read(Actor).CurrentEnergy.Value, Is.EqualTo(70));
            Assert.That(energy.Read(Actor).LastResetTurnId, Is.EqualTo(2));
            energy.Apply(Trusted(), EnergyChange.Reset(Actor, 3));
            Assert.That(energy.Read(Actor).CurrentEnergy.Value, Is.EqualTo(100));
        }

        [Test]
        public void OlderTurnIdNeverRefillsAgain()
        {
            var energy = new EnergyService(_context, Energy());
            energy.Register(Actor);
            energy.Apply(Trusted(), EnergyChange.Reset(Actor, 3));
            energy.Apply(Trusted(), EnergyChange.Spend(Actor, new EnergyAmount(50)));

            var result = energy.Apply(Trusted(), EnergyChange.Reset(Actor, 2));

            Assert.That(result.Error, Is.EqualTo(ActionError.StaleTurn));
            Assert.That(energy.Read(Actor).CurrentEnergy.Value, Is.EqualTo(50));
            Assert.That(energy.Read(Actor).LastResetTurnId, Is.EqualTo(3));
        }

        [Test]
        public void CommitBySubscriberIsDeliveredAfterTheCurrentRevision()
        {
            var characters = new CharacterService(_context);
            characters.Register(Actor, Character(100));
            bool nested = false;
            _context.Events.EventReceived += value =>
            {
                if (nested) return;
                nested = true;
                characters.ApplyDamage(Trusted(), new DamageRequest(Actor, 5, null));
                Assert.That(_context.Events.Commit(), Is.EqualTo(2));
            };
            characters.ApplyDamage(Trusted(), new DamageRequest(Actor, 10, null));

            Assert.That(_context.Events.Commit(), Is.EqualTo(1), "the caller gets its own revision");

            Assert.That(_events.Events.Select(e => e.MatchRevision), Is.EqualTo(new ulong[] { 1, 2 }));
            Assert.That(((HealthChangedEvent)_events.Events[1]).Current, Is.EqualTo(85));
        }

        [Test]
        public void CommitWithoutEventSubscribersCompletes()
        {
            var context = new GameplayContext(MatchId, new Authorization(), new Clock());
            var characters = new CharacterService(context);
            characters.Register(Actor, Character(100));
            characters.ApplyDamage(Trusted(), new DamageRequest(Actor, 10, null));

            Assert.That(context.Events.Commit(), Is.EqualTo(1));
            Assert.That(context.Events.Commit(), Is.EqualTo(1));
        }

        [Test]
        public void OperationCannotStartOverUncommittedEvents()
        {
            var characters = new CharacterService(_context);
            characters.Register(Actor, Character(100));
            characters.ApplyDamage(Trusted(), new DamageRequest(Actor, 10, null));

            Assert.Throws<System.InvalidOperationException>(() => _context.Events.BeginOperation());
            _context.Events.Commit();
            Assert.DoesNotThrow(() => _context.Events.BeginOperation());
        }

        [Test]
        public void ForeignMatchAuthorityIsRejected()
        {
            var energy = new EnergyService(_context, Energy());
            energy.Register(Actor);
            var result = energy.Apply(new AuthorityContext("other", "op"), EnergyChange.Spend(Actor, new EnergyAmount(1)));
            Assert.That(result.Error, Is.EqualTo(ActionError.Unauthorized));
        }

        [Test]
        public void DamageToZeroEliminatesInOneRevision()
        {
            var characters = new CharacterService(_context);
            characters.Register(Actor, Character(100));
            characters.ApplyDamage(Trusted(), new DamageRequest(Actor, 30, null));
            _context.Events.Commit();

            var result = characters.ApplyDamage(Trusted(), new DamageRequest(Actor, 500, 9));
            _context.Events.Commit();

            Assert.That(result.Value.CurrentHealth, Is.EqualTo(0));
            Assert.That(result.Value.Status, Is.EqualTo(CharacterStatus.Eliminated));
            Assert.That(result.Value.InitialMaxHealth, Is.EqualTo(100));
            var last = _events.Events.Skip(1).ToList();
            Assert.That(((HealthChangedEvent)last[0]).Previous, Is.EqualTo(70));
            Assert.That(last[1], Is.InstanceOf<PlayerEliminatedEvent>());
            Assert.That(last.All(e => e.MatchRevision == 2));
        }

        [Test]
        public void EliminatedGoblinTakesNoFurtherDamage()
        {
            var characters = new CharacterService(_context);
            characters.Register(Actor, Character(50));
            characters.ApplyDamage(Trusted(), new DamageRequest(Actor, 50, null));

            Assert.That(characters.ApplyDamage(Trusted(), new DamageRequest(Actor, 1, null)).Error,
                Is.EqualTo(ActionError.InvalidTarget));
            Assert.That(characters.ApplyDamage(Trusted(), new DamageRequest(Actor, 0, null)).Error,
                Is.EqualTo(ActionError.InvalidArgument));
        }

        [Test]
        public void AbyssEliminatesOnceWithZeroHealth()
        {
            var characters = new CharacterService(_context);
            characters.Register(Actor, Character(100));

            Assert.That(characters.TryEliminateInAbyss(Actor));
            Assert.That(characters.TryEliminateInAbyss(Actor), Is.False);
            _context.Events.Commit();

            Assert.That(characters.Read(Actor).CurrentHealth, Is.EqualTo(0));
            Assert.That(_events.Events.OfType<PlayerEliminatedEvent>().Count(), Is.EqualTo(1));
        }

        [Test]
        public void DiscardedEventsAreNeverPublished()
        {
            var characters = new CharacterService(_context);
            characters.Register(Actor, Character(100));
            characters.ApplyDamage(Trusted(), new DamageRequest(Actor, 10, null));
            _context.Events.Discard();

            Assert.That(_context.Events.Commit(), Is.EqualTo(0));
            Assert.That(_events.Events, Is.Empty);
        }
    }
}
