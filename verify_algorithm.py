"""Independent mirror of C# math and sentence extraction, not a C# execution."""
from pathlib import Path
import re
root=Path(__file__).parent
source=(root/'StegoDecoder.cs').read_text(encoding='utf-8')
a=re.search(r'const string Alphabet = "([^"]+)"',source)[1]
p=' .,"?!;:()-'
# Read the actual digits and pair codes from the modified C# source.
digits=re.search(r'const string Digits = "([^"]+)"',source)[1]
esc='ЙЪ'+p+digits
codes=re.search(r'const string EscapeCodes = "([^"]+)"',source)[1]
assert len(a)==33 and len(esc)==len(codes)==23 and len(set(codes))==23
assert digits=='0123456789'
assert codes[:13]=='АБВГДЕЖЗИКЛМН' and codes[13:]=='ОПРСТУФХЦЧ' 
words=lambda s:re.findall(r'[А-Яа-яЁё]+',s)
carrier=lambda s:max(words(s),key=len)
ending=lambda s:carrier(s)[-1].upper()
def encode(text,k):
 result=''
 for c in text.upper():
  raw=a[(a.index(c)-k)%len(a)] if c in a else c
  result+='Й'+codes[esc.index(raw)] if raw in esc else raw
 return result
def decode(text,k):
 out=''; i=0
 while i<len(text):
  raw=text[i];i+=1
  if raw=='Й':raw=esc[codes.index(text[i])];i+=1
  out+=a[(a.index(raw)+k)%len(a)] if raw in a else raw
 return out
bank={}; demos={}; src=(root/'StoryBank.cs').read_text(encoding='utf-8')
for letter,lines in re.findall(r"\['(.)'\] = new\[\] \{ (.*?) \},",src):
 bank[letter]=[s for s in re.findall(r'"([^"]+)"',lines) if ending(s)==letter]
 assert bank[letter], letter
for key,lines in re.findall(r'if \(endings == "([^"]+)"\) return new\[\] \{(.*?)\n        \};',src,re.S):
 demos[key]=re.findall(r'"([^"]+)"',lines)
 assert ''.join(map(ending,demos[key]))==key
for s in [s for rows in list(bank.values())+list(demos.values()) for s in rows]:
 assert 7<=len(words(s))<=40 and not re.search(r'([А-Яа-яЁё])\1{2,}',s,re.I)
 assert not re.search(r'[.!?\d\n\r]',s)
def generate(encoded):
 if encoded in demos:return demos[encoded]
 seen={};out=[]
 for c in encoded:
  n=seen.get(c,0);seen[c]=n+1;out.append(bank[c][n%len(bank[c])])
 return out
count=0
for k in list(range(-98,144))+[-2147483648,2147483647]:
 for msg in [a+p+digits,'ПРИВЕТ','У МЕНЯ СЕГОДНЯ ПОЕЗД','ЁЖ, ЙОД! ЪЬЭ','АЯ','ЯА','2026','0123456789','ПОЕЗД В 12:30','11.12.2026','-2,5','ЙЪ 009!']:
  enc=encode(msg,k); sentences=generate(enc); extr=''.join(map(ending,sentences))
  assert enc==extr and decode(extr,k)==msg
  count+=1
digit_checks=0
for k in list(range(-98,144))+[-2147483648,2147483647]:
 assert encode(digits,k)=='ЙОЙПЙРЙСЙТЙУЙФЙХЙЦЙЧ'
 assert decode('ЙОЙПЙРЙСЙТЙУЙФЙХЙЦЙЧ',k)==digits
 assert encode(p,k)=='ЙВЙГЙДЙЕЙЖЙЗЙИЙКЙЛЙМЙН'
 # Recompute the previous version's exact encoding and compare it.
 old_esc='ЙЪ'+p; old_codes='АБВГДЕЖЗИКЛМН'
 old=''
 for c in a+p:
  raw=a[(a.index(c)-k)%len(a)] if c in a else c
  old+='Й'+old_codes[old_esc.index(raw)] if raw in old_esc else raw
 assert encode(a+p,k)==old and decode(old,k)==a+p
 digit_checks+=4
assert encode('2026',21)=='ЙРЙОЙРЙФ'
assert decode('ЙАЙБЙВЙОЙЧ',0)=='ЙЪ 09'
for date,k in [('10.12',18),('11.12',19)]:
 enc=encode('ПРИВЕТ',k); sentences=generate(enc)
 assert len(sentences)==6 and decode(''.join(map(ending,sentences)),k)=='ПРИВЕТ'
 print(date,enc,[(carrier(s),ending(s)) for s in sentences])
 filename='example_story_hello.txt' if k==18 else 'example_story_hello_11-12.txt'
 (root/filename).write_text(f'Сегодня {date}, за окном -4 °C.\n\n'+'. '.join(sentences)+'.\n',encoding='utf-8-sig')
example=[
 'В этот тихий зимний день я вышел из дома и пошёл к реке',
 'На углу площади горел светофор, и я встал у края дороги',
 'За дорогой открылся удивительный вид на мост и старые дома',
 'У воды было необыкновенно тихо, и я слышал лишь шум реки',
 'У моста меня уже ждал давний школьный друг, и мы шли вдоль реки',
 'У воды наш разговор вновь зашёл о доме, где мы жили в детстве',
 'Вдали был виден знакомый силуэт башни, и мы решили идти к ней',
 'У самой башни стоял фотограф, он снял нас на фоне реки и моста',
]
assert ''.join(map(ending,example))==encode('2026',21) and len(example)==8
assert decode(''.join(map(ending,example)),21)=='2026'
(root/'example_story_2026.txt').write_text('Сегодня 11.12, за окном -2 °C.\n\n'+'. '.join(example)+'.\n',encoding='utf-8-sig')
print('2026',[(carrier(s),ending(s)) for s in example])
print(f'PASS: {count} independent round trips; {digit_checks} digit and backward-compatibility checks; {len(bank)} carrier endings; two 7-sentence examples and one 9-sentence example. No C# runtime or live HTTP calls.')
