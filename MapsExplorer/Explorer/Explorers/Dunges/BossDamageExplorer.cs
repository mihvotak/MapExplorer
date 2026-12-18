using MapsExplorer;
using System.Collections.Generic;
using System.IO;
using System.Text;

public class DamageRange
{
	public int Min = int.MaxValue;
	public int Max = int.MinValue;
	public int Count;
	public long Total;
	public string MaxHitLink;

	public void Add(int damage, string hitLink)
	{
		if (damage < Min)
			Min = damage;
		if (damage > Max)
		{
			Max = damage;
			MaxHitLink = hitLink;
		}
		Count++;
		Total += damage;
	}

	public double Average { get { return Count == 0 ? 0 : (double)Total / Count; } }
}

public class BossDamageExplorer : ExplorerBase
{
	public override void Work()
	{
		StringBuilder builder = new StringBuilder();
		Dictionary<Ability, DamageRange> ranges = new Dictionary<Ability, DamageRange>();
		List<string> highDamageHitLinks = new List<string>();

		for (int i = 0; i < _resultLines.Count; i++)
		{
			LogLine line = _resultLines[i];
			Dunge dunge = DungeonLogHandler.GetDunge(line, _dungeonExploreMode);
			if (dunge == null)
			{
				_errors.Add(line.Link + ": " + DungeonLogHandler.LastError);
				DungeonLogHandler.LastError = null;
				continue;
			}
			if (line.DungeKind == DungeKind.Бесшумности || line.DungeKind2 == DungeKind.Бесшумности
				|| dunge.StartKind == DungeKind.Бесшумности || dunge.StartKind2 == DungeKind.Бесшумности)
			{
				ReportProgress(i);
				continue;
			}

			for (int ii = 0; ii < dunge.Bosses.Count; ii++)
			{
				Boss boss = dunge.Bosses[ii];
				if (boss.Num == 0)
					continue;
				if (boss.Abils.Count != 1)
					continue;
				if (boss.Abils.Contains(Ability.зовущий)
					|| boss.Abils.Contains(Ability.мутирующий) || boss.Abils.Contains(Ability.крепчающий) || boss.Abils.Contains(Ability.бойкий))
					continue;
				Cell bossCell = dunge.GetCell(boss.Pos);
				int entryStep = bossCell.Step;
				if (boss.Name != null && entryStep >= 0 && entryStep < dunge.StepTexts.Length
					&& dunge.StepTexts[entryStep] != null
					&& dunge.StepTexts[entryStep].Exists(text => text.Contains("+" + boss.Name + "+")))
					continue;

				for (int st = 0; st < boss.InfluencesByStep.Length; st++)
				{
					// Even-indexed steps are boss turns; skip turns affected by an influence.
					if (st >= 60 || st % 2 != 0 || boss.InfluencesByStep[st] > 0)
						continue;
					if (st + 1 >= boss.Hps.Count || boss.TextLines[st] == null || boss.TextLines[st].Count == 0)
						continue;

					int[] before = boss.Hps[st];
					int[] after = boss.Hps[st + 1];
					if (before.Length != after.Length)
						continue;
					string hitLink = line.GetBossLink(boss.Num) + "&s=" + st;

					Ability ability = boss.Abils[0];
					int sharedPiercingDamage = -1;
					if (ability == Ability.пробивающий)
					{
						int aliveHeroes = 0;
						bool equalDamageToAll = true;
						for (int heroIndex = 0; heroIndex < dunge.Members.Count && heroIndex < before.Length - 1; heroIndex++)
						{
							if (before[heroIndex] <= 1)
								continue;
							aliveHeroes++;
							int damage = before[heroIndex] - after[heroIndex];
							if (damage <= 0 || (sharedPiercingDamage != -1 && damage != sharedPiercingDamage))
								equalDamageToAll = false;
							sharedPiercingDamage = damage;
						}
						if (aliveHeroes <= 1 || !equalDamageToAll)
							continue;
						if (!ranges.ContainsKey(ability))
							ranges[ability] = new DamageRange();
						ranges[ability].Add(sharedPiercingDamage, hitLink);
						if (sharedPiercingDamage > 102)
							highDamageHitLinks.Add(hitLink);
					}

					for (int heroIndex = 0; heroIndex < dunge.Members.Count && heroIndex < after.Length - 1; heroIndex++)
					{
						int damage = before[heroIndex] - after[heroIndex];
						if (damage <= 0)
							continue;
						if (ability != Ability.пробивающий)
						{
							if (!ranges.ContainsKey(ability))
								ranges[ability] = new DamageRange();
							ranges[ability].Add(damage, hitLink);
						}
						if (damage > 102)
							highDamageHitLinks.Add(hitLink);

						List<string> columns = new List<string>();
						columns.Add(dunge.StartKind.ToString() + (dunge.StartKind2 != DungeKind.Обыденности ? "+" + dunge.StartKind2 : ""));
						columns.Add(line.GetBossLink(boss.Num) + "&s=" + st);
						columns.Add(st.ToString());
						columns.Add(dunge.Members[heroIndex].God);
						columns.Add(dunge.Members[heroIndex].Hero);
						columns.Add(before[heroIndex].ToString());
						columns.Add(damage.ToString());
						columns.Add(after[heroIndex].ToString());
						columns.Add(boss.Name);
						columns.Add(boss.AllAbilsStr);
						columns.Add(boss.TextLines[st][0].Text);
						builder.Append(string.Join("\t", columns) + "\n");
					}
				}
			}
			ReportProgress(i);
		}

		builder.Append("\nТип босса\tДиапазон урона\tСредний урон\tКоличество\n");
		DamageRange piercingRange;
		ranges.TryGetValue(Ability.пробивающий, out piercingRange);
		foreach (KeyValuePair<Ability, DamageRange> item in ranges)
		{
			DamageRange range = item.Value;
			builder.Append(item.Key + "\t" + range.Min + "-" + range.Max + "\t"
				+ range.Average.ToString("F2") + "\t" + range.Count + "\n");
		}
		builder.Append("Максимальный урон одноабильного пробивающего: "
			+ (piercingRange == null ? "нет данных" : piercingRange.Max + "\t" + piercingRange.MaxHitLink) + "\n");
		builder.Append("\nСсылки на удары с уроном больше 102:\n");
		foreach (string hitLink in highDamageHitLinks)
			builder.Append(hitLink + "\n");

		builder.Append("\nDunges\t" + _resultLines.Count + "\n");
		string exploreRes = builder.ToString();
		File.WriteAllText(Paths.ResultsDir + "/BossDamageResult.txt", exploreRes);
		TableText = exploreRes;
		ResultText += ErrorsListString;
	}
}
