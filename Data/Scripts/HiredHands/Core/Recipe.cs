using System.Collections.Generic;

namespace HiredHands.Core
{
	/// <summary>One recipe that makes a meal, read from a blueprint (mods' recipes count).</summary>
	public class Recipe
	{
		/// <summary>The blueprint, as its definition id text.</summary>
		public string Id = string.Empty;

		/// <summary>What one of the meals does (<see cref="ItemEffect.Id"/> is the meal's item id text).</summary>
		public ItemEffect Meal = new ItemEffect();

		/// <summary>Meals one run makes.</summary>
		public int Amount = 1;

		/// <summary>How long one run takes at a Food Processor, in seconds.</summary>
		public double Seconds = 1;

		/// <summary>What one run takes: item id text and count.</summary>
		public Dictionary<string, int> Inputs = new Dictionary<string, int>();

		/// <summary>The meal's short name (<see cref="Cooking.MealName"/>).</summary>
		public string Name
		{
			get { return Cooking.MealName(Meal == null ? string.Empty : Meal.Id); }
		}
	}
}
