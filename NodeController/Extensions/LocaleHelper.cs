using Game.UI.Localization;
using Game.UI.Tooltip;

namespace NodeController.Extensions {
	using System.Collections.Generic;
	using System.IO;
	using System.Text;
	using Game.SceneFlow;
	using Colossal.Json;
	using Colossal;

    public class LocaleHelper
	{
		private readonly Dictionary<string, Dictionary<string, string>> _locale;

		public LocaleHelper(string dictionaryResourceName)
		{
			var assembly = GetType().Assembly;

			_locale = new Dictionary<string, Dictionary<string, string>>
			{
				[string.Empty] = GetDictionary(dictionaryResourceName)
			};

			foreach (var name in assembly.GetManifestResourceNames())
			{
				if (name == dictionaryResourceName || !name.Contains(Path.GetFileNameWithoutExtension(dictionaryResourceName) + "."))
				{
					continue;
				}

				var key = Path.GetFileNameWithoutExtension(name);

				_locale[key.Substring(key.LastIndexOf('.') + 1)] = GetDictionary(name);
			}

			Dictionary<string, string> GetDictionary(string resourceName)
			{
				using var resourceStream = assembly.GetManifestResourceStream(resourceName);
				if (resourceStream == null)
				{
					return new Dictionary<string, string>();
				}

				using var reader = new StreamReader(resourceStream, Encoding.UTF8);
				JSON.MakeInto<Dictionary<string, string>>(JSON.Load(reader.ReadToEnd()), out var dictionary);

				return dictionary;
			}
		}

		public static string? Translate(string? id, string? fallback = null)
		{
			if (id is not null && GameManager.instance.localizationManager.activeDictionary.TryGetValue(id, out var result))
			{
				return result;
			}

			return fallback ?? id;
		}

		internal static string? GetTooltip(string key)
		{
			return Translate($"Tooltip.LABEL[{Mod.ModName}.{key}]");
		}
		
		internal static string? GetAction(string key)
		{
			return Translate($"Common.ACTION[{Mod.ModName}.{Mod.ModName}.{nameof(Mod)}/{key}]");
		}
		internal static string? GetAction2(string type, string key)
		{
			return Translate($"Common.ACTION[{Mod.ModName}.HintTooltip.{type}/{key}]");
		}
		public static StringTooltip GetTooltipWithIcon(string key, string? icon = null)
    {
        var path = $"Tooltip.LABEL[{Mod.ModName}.{key}]";
        return new StringTooltip { path = path, icon = icon, value = LocalizedString.Id(path) };
    }

		public IEnumerable<DictionarySource> GetAvailableLanguages()
		{
			foreach (var item in _locale)
			{
				yield return new DictionarySource(item.Key is "" ? "en-US" : item.Key, item.Value);
			}
		}

		public class DictionarySource : IDictionarySource
		{
			private readonly Dictionary<string, string> _dictionary;

			public DictionarySource(string localeId, Dictionary<string, string> dictionary)
			{
				LocaleId = localeId;
				_dictionary = dictionary;
			}

			public string LocaleId { get; }

			public IEnumerable<KeyValuePair<string, string>> ReadEntries(IList<IDictionaryEntryError> errors, Dictionary<string, int> indexCounts)
			{
				return _dictionary;
			}

			public void Unload() { }
		}
	}
}
