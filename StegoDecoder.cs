using System.Text;
using System.Text.RegularExpressions;
namespace StegoText;
public record Step(int Number, string Word, string Input, string Calculation, string Output);
public static class StegoDecoder
{
 public const string Alphabet = "АБВГДЕЁЖЗИЙКЛМНОПРСТУФХЦЧШЩЪЫЬЭЮЯ";
 public const string Punctuation = " .,\"?!;:()-";
 public const string Digits = "0123456789";
 public const string Supported = Alphabet + Punctuation + Digits;
 // Й is an escape prefix. Keep all existing pairs unchanged; append digits ЙО–ЙЧ.
 // Digits and punctuation are decoded directly, without the alphabet shift.
 public const string Escaped = "ЙЪ" + Punctuation + Digits;
 public const string EscapeCodes = "АБВГДЕЖЗИКЛМНОПРСТУФХЦЧ";
 public static int Wrap(long x) => (int)(((x % Alphabet.Length) + Alphabet.Length) % Alphabet.Length);
 public static string Show(char c) => c == ' ' ? "Пробел" : c.ToString();
 public static (int Day, int Month) ParseDate(string date)
 {
  var m=Regex.Match(date.Trim(), @"^(\d{2})\.(\d{2})$");
  if(!m.Success) throw new ArgumentException("Введите дату в формате 03.12.");
  int day=int.Parse(m.Groups[1].Value), month=int.Parse(m.Groups[2].Value);
  if(month<1 || month>12 || day<1 || day>DateTime.DaysInMonth(2000,month)) throw new ArgumentException("Некорректная дата.");
  return (day,month);
 }
 public static int ParseTemp(string input)
 {
  if(!int.TryParse(input.Trim().Replace('−','-'),out int t)||t < -100 || t > 100) throw new ArgumentException("Введите целую температуру от -100 до +100 °C.");
  return t;
 }
 // The header is metadata, not one of the carrier sentences.
 public static string FormatHeader(string date,int temperature)
 {
  var (day,month)=ParseDate(date);
  return FormattableString.Invariant($"Сегодня {day:00}.{month:00}, за окном {temperature} °C.");
 }
 public static (string Date,int Temperature,string Body)? ReadHeader(string container)
 {
  var match=Regex.Match(container, @"\A[\s\uFEFF]*Сегодня[ \t]+(\d{2}\.\d{2})[ \t]*,[ \t]*за[ \t]+окном[ \t]+([+\-−]?\d{1,3})[ \t]*°[ \t]*[CС][ \t]*\.",
      RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
  if(!match.Success) return null;
  string date=match.Groups[1].Value;
  ParseDate(date);
  int temp=ParseTemp(match.Groups[2].Value);
  return (date,temp,container[match.Length..].Trim());
 }
 public static string EncodeEndings(string message,int key)
 {
  var result = new StringBuilder();
  foreach(char c in message.ToUpperInvariant())
  {
   int index=Supported.IndexOf(c);
   if(index<0) throw new ArgumentException("Допустимы русские буквы, цифры 0–9, пробелы и знаки: . , \" ? ! ; : ( ) -");
   char raw=index<Alphabet.Length ? Alphabet[Wrap((long)index-key)] : c;
   int escape=Escaped.IndexOf(raw);
   if(escape>=0) result.Append('Й').Append(EscapeCodes[escape]);
   else result.Append(raw);
  }
  if(result.Length==0) throw new ArgumentException("Введите сообщение.");
  return result.ToString();
 }
 public static (string Text,List<Step> Steps) DecodeEndings(string endings,int key,IReadOnlyList<string>? words=null)
 {
  endings=new string(endings.ToUpperInvariant().Where(c=>!char.IsWhiteSpace(c)).ToArray());
  if(endings.Length==0) throw new ArgumentException("Нет букв для извлечения.");
  var steps=new List<Step>(); var result=new StringBuilder();
  for(int i=0;i<endings.Length;i++)
  {
   int start=i; char raw=endings[i];
   if(raw=='Й')
   {
    if(++i>=endings.Length) throw new ArgumentException("Незавершённая служебная пара Й.");
    int escape=EscapeCodes.IndexOf(endings[i]);
    if(escape<0) throw new ArgumentException("Неверная служебная пара после Й.");
    raw=Escaped[escape];
   }
   else if(Escaped.Contains(raw)) throw new ArgumentException("Символ должен быть записан служебной парой.");
   int a=Alphabet.IndexOf(raw);
   if(a<0 && !Punctuation.Contains(raw) && !Digits.Contains(raw)) throw new ArgumentException("Недопустимая буква.");
   int r=a<0 ? -1 : Wrap((long)a+key);
   char decoded=r<0 ? raw : Alphabet[r]; result.Append(decoded);
   steps.Add(new Step(steps.Count+1,words is null?"—":string.Join(" / ",words.Skip(start).Take(i-start+1)),endings.Substring(start,i-start+1),r<0 ? "Служебная пара" : $"{a+1} + ({key}) → {r+1}",Show(decoded)));
  }
  return (result.ToString(),steps);
 }
 // The first longest Russian word is selected in case of a tie.
 public static (string Letters,List<string> Words) ExtractText(string container)
 {
  var words = new List<string>();
  foreach(string sentence in Regex.Split(container.Trim(), @"[.!?]+"))
  {
   var longest = Regex.Matches(sentence, @"[А-Яа-яЁё]+").Cast<Match>()
      .Select(m => m.Value).OrderByDescending(w => w.Length).FirstOrDefault();
   if(longest != null) words.Add(longest);
  }
  if(words.Count == 0) throw new ArgumentException("В тексте нет русских слов для извлечения.");
  return (new string(words.Select(w => char.ToUpperInvariant(w[^1])).ToArray()), words);
 }
}
