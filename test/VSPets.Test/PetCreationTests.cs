using VSPets.Models;
using VSPets.Pets;
using VSPets.Services;

namespace VSPets.Test;

[TestClass]
public class PetCreationTests
{
    [TestMethod]
    public void Cat_HasCorrectPetType()
    {
        var cat = new Cat(PetColor.Orange);

        Assert.AreEqual(PetType.Cat, cat.PetType);
    }

    [TestMethod]
    public void Dog_HasCorrectPetType()
    {
        var dog = new Dog(PetColor.Brown);

        Assert.AreEqual(PetType.Dog, dog.PetType);
    }

    [TestMethod]
    public void Cat_HasExpectedEmoji()
    {
        var cat = new Cat(PetColor.Orange);

        Assert.AreEqual("🐱", cat.Emoji);
    }

    [TestMethod]
    public void Dog_HasExpectedEmoji()
    {
        var dog = new Dog(PetColor.Brown);

        Assert.AreEqual("🐕", dog.Emoji);
    }

    [TestMethod]
    public void Cat_CreateRandom_ReturnsValidCat()
    {
        Cat cat = Cat.CreateRandom();

        Assert.IsNotNull(cat);
        Assert.AreEqual(PetType.Cat, cat.PetType);
        Assert.IsFalse(string.IsNullOrEmpty(cat.Name));
    }

    [TestMethod]
    public void Dog_CreateRandom_ReturnsValidDog()
    {
        Dog dog = Dog.CreateRandom();

        Assert.IsNotNull(dog);
        Assert.AreEqual(PetType.Dog, dog.PetType);
        Assert.IsFalse(string.IsNullOrEmpty(dog.Name));
    }

    [TestMethod]
    public void Cat_CustomName_IsPreserved()
    {
        var cat = new Cat(PetColor.Black, "Pixel");

        Assert.AreEqual("Pixel", cat.Name);
    }

    [TestMethod]
    public void Cat_NameCanBeChanged()
    {
        var cat = new Cat(PetColor.Orange);

        cat.Name = "Debug";

        Assert.AreEqual("Debug", cat.Name);
    }

    [TestMethod]
    public void Cat_ColorIsPreserved()
    {
        var cat = new Cat(PetColor.Black);

        Assert.AreEqual(PetColor.Black, cat.Color);
    }

    [TestMethod]
    public void Cat_DefaultSizeIsSmall()
    {
        var cat = new Cat(PetColor.Orange);

        Assert.AreEqual(PetSize.Small, cat.Size);
    }

    [TestMethod]
    public void Cat_GetPossibleColors_ReturnsNonEmptyArray()
    {
        var cat = new Cat(PetColor.Orange);

        PetColor[] colors = cat.GetPossibleColors();

        Assert.IsNotEmpty(colors);
    }

    [TestMethod]
    public void Cat_HelloMessageIsNotEmpty()
    {
        var cat = new Cat(PetColor.Orange);

        Assert.IsFalse(string.IsNullOrEmpty(cat.HelloMessage));
    }

    [TestMethod]
    public void PetManager_CreatePet_ReturnsCorrectType()
    {
        IPet cat = PetManager.Instance.CreatePet(PetType.Cat, PetColor.Orange);
        IPet dog = PetManager.Instance.CreatePet(PetType.Dog, PetColor.Brown);

        Assert.AreEqual(PetType.Cat, cat.PetType);
        Assert.AreEqual(PetType.Dog, dog.PetType);
    }

    [TestMethod]
    public void PetManager_CreatePet_NullColor_CreatesRandom()
    {
        IPet cat = PetManager.Instance.CreatePet(PetType.Cat, null);

        Assert.IsNotNull(cat);
        Assert.AreEqual(PetType.Cat, cat.PetType);
    }

    [TestMethod]
    [DataRow(PetType.Cat)]
    [DataRow(PetType.Dog)]
    [DataRow(PetType.Fox)]
    [DataRow(PetType.Bear)]
    [DataRow(PetType.Axolotl)]
    [DataRow(PetType.Clippy)]
    [DataRow(PetType.RubberDuck)]
    [DataRow(PetType.Turtle)]
    [DataRow(PetType.Bunny)]
    [DataRow(PetType.Raccoon)]
    [DataRow(PetType.TRex)]
    [DataRow(PetType.Wolf)]
    [DataRow(PetType.Bird)]
    [DataRow(PetType.Fish)]
    [DataRow(PetType.Tiger)]
    public void PetManager_CreatePet_AllTypesSucceed(PetType petType)
    {
        IPet pet = PetManager.Instance.CreatePet(petType, null);

        Assert.IsNotNull(pet);
        Assert.AreEqual(petType, pet.PetType);
    }

    [TestMethod]
    public void TransitionTuning_CatVsBear_HasDistinctProfiles()
    {
        var cat = new Cat();
        var bear = new Bear();

        Assert.IsLessThan(bear.TransitionDurationSeconds, cat.TransitionDurationSeconds,
            "Cat transitions should be quicker than bear transitions.");
        Assert.IsGreaterThan(bear.TransitionIntensity, cat.TransitionIntensity,
            "Cat transitions should be more pronounced than bear transitions.");
    }

    [TestMethod]
    public void TransitionTuning_FoxVsDog_HasDistinctProfiles()
    {
        var fox = new Fox();
        var dog = new Dog();

        Assert.IsLessThan(dog.TransitionDurationSeconds, fox.TransitionDurationSeconds,
            "Fox transitions should be quicker than dog transitions.");
        Assert.IsGreaterThan(dog.TransitionIntensity, fox.TransitionIntensity,
            "Fox transitions should be slightly more pronounced than dog transitions.");
    }

    [TestMethod]
    public void TransitionTuning_TurtleBunnyBird_AreDistinct()
    {
        var turtle = new Turtle();
        var bunny = new Bunny();
        var bird = new Bird();

        Assert.IsGreaterThan(bunny.TransitionDurationSeconds, turtle.TransitionDurationSeconds,
            "Turtle transitions should be slower than bunny transitions.");
        Assert.IsGreaterThan(turtle.TransitionIntensity, bunny.TransitionIntensity,
            "Bunny transitions should be stronger than turtle transitions.");

        Assert.IsGreaterThan(bunny.TransitionIntensity, bird.TransitionIntensity,
            "Bird transitions should be strongest among the quick small pets.");
        Assert.IsLessThan(bunny.TransitionDurationSeconds, bird.TransitionDurationSeconds,
            "Bird transitions should be quicker than bunny transitions.");
    }

    [TestMethod]
    public void TransitionTuning_RemainingSpecies_HaveIntentionalProfiles()
    {
        var tRex = new TRex();
        var tiger = new Tiger();
        var fish = new Fish();
        var axolotl = new Axolotl();
        var rubberDuck = new RubberDuck();
        var clippy = new Clippy();
        var dog = new Dog();

        Assert.IsLessThan(tiger.TransitionDurationSeconds, tRex.TransitionDurationSeconds,
            "T-Rex transitions should be quicker than tiger transitions.");
        Assert.IsGreaterThan(tiger.TransitionIntensity, tRex.TransitionIntensity,
            "T-Rex transitions should be stronger than tiger transitions.");

        Assert.IsLessThan(rubberDuck.TransitionDurationSeconds, tiger.TransitionDurationSeconds,
            "Tiger transitions should be quicker than rubber duck transitions.");
        Assert.IsGreaterThan(rubberDuck.TransitionIntensity, tiger.TransitionIntensity,
            "Tiger transitions should be stronger than rubber duck transitions.");

        Assert.IsGreaterThan(rubberDuck.TransitionIntensity, clippy.TransitionIntensity,
            "Clippy transitions should be more pronounced than rubber duck transitions.");

        Assert.IsGreaterThan(dog.TransitionDurationSeconds, fish.TransitionDurationSeconds,
            "Fish transitions should be slower than dog transitions.");
        Assert.IsGreaterThan(dog.TransitionDurationSeconds, axolotl.TransitionDurationSeconds,
            "Axolotl transitions should be slower than dog transitions.");
        Assert.IsGreaterThan(fish.TransitionIntensity, dog.TransitionIntensity,
            "Fish transitions should be softer than dog transitions.");
        Assert.IsGreaterThan(axolotl.TransitionIntensity, dog.TransitionIntensity,
            "Axolotl transitions should be softer than dog transitions.");
    }

    [TestMethod]
    public void IdleMicroMotionProfiles_FastAndSlowSpecies_AreDistinct()
    {
        var bird = new Bird();
        var turtle = new Turtle();
        var fish = new Fish();
        var tiger = new Tiger();

        Assert.IsGreaterThan(turtle.IdleBobAmplitudePixels, bird.IdleBobAmplitudePixels,
            "Bird should have a larger idle bob amplitude than turtle.");
        Assert.IsGreaterThan(turtle.IdleBobCyclesPerSecond, bird.IdleBobCyclesPerSecond,
            "Bird should bob faster than turtle.");
        Assert.IsGreaterThan(fish.IdleTiltAmplitudeDegrees, tiger.IdleTiltAmplitudeDegrees,
            "Tiger should tilt more than fish during idle micro-motion.");
    }

    [TestMethod]
    public void PetData_PropertiesRoundTrip()
    {
        var data = new PetData
        {
            Name = "Tester",
            PetType = PetType.Cat,
            Color = PetColor.Orange,
            Size = PetSize.Medium
        };

        Assert.AreEqual("Tester", data.Name);
        Assert.AreEqual(PetType.Cat, data.PetType);
        Assert.AreEqual(PetColor.Orange, data.Color);
        Assert.AreEqual(PetSize.Medium, data.Size);
    }
}
