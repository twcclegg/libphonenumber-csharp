/*
 * Copyright (C) 2010-2011 David Drysdale <dmd@lurklurk.org>
 * Copyright (C) 2011 Patrick Mezard <pmezard@gmail.com>
 *
 * Licensed under the Apache License, Version 2.0 (the "License");
 * you may not use this file except in compliance with the License.
 * You may obtain a copy of the License at
 *
 * http://www.apache.org/licenses/LICENSE-2.0
 *
 * Unless required by applicable law or agreed to in writing, software
 * distributed under the License is distributed on an "AS IS" BASIS,
 * WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
 * See the License for the specific language governing permissions and
 * limitations under the License.
 */
import java.io.PrintStream;
import java.io.UnsupportedEncodingException;
import java.util.Locale;
import java.util.Arrays;
import java.util.HashMap;
import java.util.TreeSet;
/*
 * Dumps country names per language from java.util.Locale as the pipe-delimited text that
 * PhoneNumbers.MetadataBuilder turns into per-country binary resources. Use it like:
 * $ javac DumpLocale.java && java DumpLocale > ../resources/locale/country_names.txt
 */


class DumpLocale {
  private static PrintStream out;

  /*
   * Names are written as-is. The delimiter and newline are the only characters that would break
   * the format, and no java.util.Locale country name contains either; bail loudly rather than
   * emit a file the builder would silently misparse.
   */
  private static void printName(String name) {
    if (name.indexOf('|') >= 0 || name.indexOf('\n') >= 0 || name.indexOf('\r') >= 0) {
      throw new IllegalStateException("country name is not representable in this format: " + name);
    }
    out.print(name);
  }

  private static void printProperty(String propName) {
    String propVal = System.getProperty(propName, null);
    if (propVal != null) {
      out.println("# " + propName + "=" + propVal);
    }
  }

  private static void printProlog() {
    out.println("# Country names by language, generated from java.util.Locale by lib/DumpLocale.java.");
    out.println("# Format: <region code>|<ISO 639-1 language>|<name>");
    out.println("# A language may carry a region (zh_TW); listed only where its name differs from the bare language's.");
    out.println("# Region codes are the ISO 3166-1 codes from Locale.getISOCountries(), plus AC, TA and XK.");
    out.println("# A name of *xx means 'the name for language xx in this country', stored once.");
    out.println("#");
    out.println("# Auto-generated file, do not edit by hand. Generation info:");
    printProperty("java.version");
    printProperty("java.vendor");
  }

  /*
   * The locales whose region can change a country name, such as zh_TW, which is written in
   * Traditional Chinese where zh is Simplified. Limited to the locales the JDK lists. For any other
   * pairing it answers as for the bare language, except es_JP and the legacy codes mo and tl.
   */
  private static TreeSet<String> regionalLocales(String[] all_langs) {
    TreeSet<String> iso_langs = new TreeSet<String>(Arrays.asList(all_langs));
    TreeSet<String> regional = new TreeSet<String>();
    for (Locale locale : Locale.getAvailableLocales()) {
      if (iso_langs.contains(locale.getLanguage())
          && locale.getCountry().length() == 2
          && locale.getScript().isEmpty()
          && locale.getVariant().isEmpty()) {
        regional.add(locale.getLanguage() + "_" + locale.getCountry());
      }
    }
    return regional;
  }

  public static void main(String[] args) throws UnsupportedEncodingException {
    // Names are non-ASCII for most languages, and the file is read back as UTF-8.
    out = new PrintStream(System.out, true, "UTF-8");
    printProlog();
    // libphonenumber also uses three region codes that are not ISO 3166-1 countries: AC (Ascension
    // Island), TA (Tristan da Cunha) and XK (Kosovo). java.util.Locale still names them, and the
    // Java geocoder falls back to that name, so dump them too.
    TreeSet<String> all_countries = new TreeSet<String>(Arrays.asList(Locale.getISOCountries()));
    all_countries.addAll(Arrays.asList("AC", "TA", "XK"));
    String[] all_langs = Locale.getISOLanguages();
    TreeSet<String> regional_locales = regionalLocales(all_langs);
    for (String country: all_countries) {
      // Name => first language code that maps to that name, for this country only. Sharing one
      // map across countries lets a name claimed by an earlier country alias a language the
      // current one has no entry for, which resolves to nothing at lookup time.
      HashMap<String, String> name_to_lang = new HashMap<String, String>();
      Locale country_locale = new Locale("", country);
      for (String lang: all_langs) {
        Locale lang_locale = new Locale(lang);
        String country_in_lang = country_locale.getDisplayCountry(lang_locale);
        // For a code it has no name for in this language, Locale gives back the code itself
        // (for example "AC" in kl). Keep it: the Java geocoder returns that code too.
        if ((country_in_lang != null) && (country_in_lang.length() != 0)) {
          printEntry(country, lang, country_in_lang, name_to_lang);
        }
      }
      for (String regional: regional_locales) {
        String lang = regional.substring(0, regional.indexOf('_'));
        String region = regional.substring(regional.indexOf('_') + 1);
        String name = country_locale.getDisplayCountry(new Locale(lang, region));
        if (name.length() != 0 && !name.equals(country_locale.getDisplayCountry(new Locale(lang)))) {
          printEntry(country, regional, name, name_to_lang);
        }
      }
    }
  }

  private static void printEntry(String country, String lang, String name,
      HashMap<String, String> name_to_lang) {
    String previous_lang = name_to_lang.get(name);
    out.print(country);
    out.print("|");
    out.print(lang);
    out.print("|");
    if (previous_lang != null) {
      // Already seen this name before. Store it as "*<otherlang>"; this saves about 30%.
      out.print("*");
      out.println(previous_lang);
    } else {
      // First time we've seen this name
      name_to_lang.put(name, lang);
      printName(name);
      out.println();
    }
  }
}
