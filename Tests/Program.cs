using StegoText;
using System.Net;
using System.Text.Json;
using System.Text;

int checks=0;
void Check(bool ok,string name){if(!ok)throw new Exception(name);checks++;}
void Throws(Action action,string name){try{action();}catch(ArgumentException){checks++;return;}throw new Exception(name);}
var local=new AiSettings(AiProvider.Local,"","");
var gemini=new AiSettings(AiProvider.Gemini,"test-key",AiSettings.DefaultModel(AiProvider.Gemini));
var groq=new AiSettings(AiProvider.Groq,"test-key",AiSettings.DefaultModel(AiProvider.Groq));
foreach(int key in Enumerable.Range(-98,242).Concat(new[]{int.MinValue,int.MaxValue}))
{
    string message=StegoDecoder.Supported;
    string encoded=StegoDecoder.EncodeEndings(message,key);
    Check(StegoDecoder.DecodeEndings(encoded,key).Text==message,"Alphabet round trip "+key);
    var result=await AiGenerator.GenerateAsync(encoded,"03.12",-14,local);
    var extracted=StegoDecoder.ExtractText(result.Text);
    Check(extracted.Letters==encoded,"Local carrier "+key);
    Check(StegoDecoder.DecodeEndings(extracted.Letters,key).Text==message,"Local round trip "+key);
}
foreach(var (date,temp) in new[]{("10.12",-4),("11.12",-4)})
{
    var (day,month)=StegoDecoder.ParseDate(date); int key=day+month+temp;
    string endings=StegoDecoder.EncodeEndings("ПРИВЕТ",key);
    Check(endings.Length==6,"Six data sentences for greeting");
    var result=await AiGenerator.GenerateAsync(endings,date,temp,local);
    string full=StegoDecoder.FormatHeader(date,temp)+"\n\n"+result.Text;
    var header=StegoDecoder.ReadHeader(full);
    Check(header is not null,"Read header");
    var extracted=StegoDecoder.ExtractText(header!.Value.Body);
    Check(extracted.Words.Count+1==7,"Seven sentences including header");
    Check(StegoDecoder.DecodeEndings(extracted.Letters,key).Text=="ПРИВЕТ","Greeting");
}
const string digitPairs="ЙОЙПЙРЙСЙТЙУЙФЙХЙЦЙЧ";
foreach(int key in Enumerable.Range(-98,242).Concat(new[]{int.MinValue,int.MaxValue}))
{
    Check(StegoDecoder.EncodeEndings("0123456789",key)==digitPairs,"Digit encoding "+key);
    Check(StegoDecoder.DecodeEndings(digitPairs,key).Text=="0123456789","Digit decoding "+key);
    Check(StegoDecoder.EncodeEndings(StegoDecoder.Punctuation,key)=="ЙВЙГЙДЙЕЙЖЙЗЙИЙКЙЛЙМЙН","Old punctuation pairs "+key);
}
Check(StegoDecoder.EncodeEndings("2026",21)=="ЙРЙОЙРЙФ","2026 service pairs");
var digitStory=await AiGenerator.GenerateAsync("ЙРЙОЙРЙФ","11.12",-2,local);
Check(StegoDecoder.ExtractText(digitStory.Text).Words.Count+1==9,"2026 nine sentences with header");
Check(StegoDecoder.DecodeEndings(StegoDecoder.ExtractText(digitStory.Text).Letters,21).Text=="2026","2026 carrier round trip");
Check(StegoDecoder.DecodeEndings("ЙАЙБЙВЙОЙЧ",0).Text=="ЙЪ 09","Old and new pairs side by side");
Throws(()=>StegoDecoder.DecodeEndings("0",0),"Digits require a pair");
Throws(()=>StegoDecoder.EncodeEndings("١",0),"Only ASCII digits supported");
foreach(string message in new[]{"У МЕНЯ СЕГОДНЯ ПОЕЗД","ЁЖ, ЙОД! ЪЬЭ","АЯ","ЯА","2026","0123456789","ПОЕЗД В 12:30","11.12.2026","-2,5","ЙЪ 009!"})
{
    string endings=StegoDecoder.EncodeEndings(message,18);
    var result=await AiGenerator.GenerateAsync(endings,"10.12",-4,local);
    Check(StegoDecoder.DecodeEndings(StegoDecoder.ExtractText(result.Text).Letters,18).Text==message,"Message "+message);
}
Throws(()=>StegoDecoder.ParseDate("31.02"),"Invalid date");
Throws(()=>StegoDecoder.ParseTemp("101"),"Invalid temperature");
Throws(()=>StegoDecoder.DecodeEndings("Й",0),"Truncated escape");
Throws(()=>StegoDecoder.DecodeEndings("ЙЯ",0),"Invalid escape");
Throws(()=>StegoDecoder.EncodeEndings("abc",0),"Invalid input");
Check(StegoDecoder.ParseTemp("−14")==-14,"Unicode minus");
string EncodeResponse(string text,AiProvider provider)=>provider==AiProvider.Gemini
    ? JsonSerializer.Serialize(new{candidates=new[]{new{finishReason="STOP",content=new{parts=new[]{new{text}}}}}})
    : JsonSerializer.Serialize(new{choices=new[]{new{message=new{content=text}}}});
foreach(var settings in new[]{gemini,groq})
{
    string valid=EncodeResponse("1: Когда я вышел из дома, у меня в сумке лежал мармелад.",settings.Provider);
    using var client=new HttpClient(new Stub(async (request,token)=>{
        string payload=await request.Content!.ReadAsStringAsync(token);
        Check(payload.Contains("мармелад")==false,"No unrelated fixed answer");
        using var doc=JsonDocument.Parse(payload);
        string prompt=settings.Provider==AiProvider.Gemini?doc.RootElement.GetProperty("contents")[0].GetProperty("parts")[0].GetProperty("text").GetString()!:doc.RootElement.GetProperty("messages")[0].GetProperty("content").GetString()!;
        Check(prompt.Contains(StegoDecoder.Alphabet)&&prompt.Contains("буква Д")&&prompt.Contains("велосипед"),"Explicit alphabet and carrier hint");
        return new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent(valid)};
    }));
    var success=await AiGenerator.GenerateAsync("Д","03.12",-14,settings,client:client);
    Check(success.AiCount==1&&StegoDecoder.ExtractText(success.Text).Letters=="Д","Valid response "+settings.Provider);
}
foreach(var settings in new[]{gemini,groq})
{
    const string expected="ЙРЙОЙРЙФ";
    string generated=string.Join("\n",StoryBank.Create(expected).Select((s,i)=>$"{i+1}: {s}."));
    using var client=new HttpClient(new Stub(async (request,token)=>{
        using var doc=JsonDocument.Parse(await request.Content!.ReadAsStringAsync(token));
        string prompt=settings.Provider==AiProvider.Gemini?doc.RootElement.GetProperty("contents")[0].GetProperty("parts")[0].GetProperty("text").GetString()!:doc.RootElement.GetProperty("messages")[0].GetProperty("content").GetString()!;
        for(int i=0;i<expected.Length;i++) Check(prompt.Contains($"{i+1}: буква {expected[i]};"),"Digit carrier prompt "+i);
        return new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent(EncodeResponse(generated,settings.Provider))};
    }));
    var result=await AiGenerator.GenerateAsync(expected,"11.12",-2,settings,client:client);
    Check(result.AiCount==8&&StegoDecoder.DecodeEndings(StegoDecoder.ExtractText(result.Text).Letters,21).Text=="2026","AI digits round trip "+settings.Provider);
}
foreach(int code in new[]{400,401,403,404,429,500,503})
{
    var handler=new Stub((_,_)=>Task.FromResult(new HttpResponseMessage((HttpStatusCode)code){Content=new StringContent("test-key")}));
    using var client=new HttpClient(handler);
    var result=await AiGenerator.GenerateAsync("ЮЯЧРУБ","10.12",-4,gemini,client:client);
    Check(result.AiCount==0&&result.Note!.Contains(code.ToString())&&!result.Note.Contains("test-key"),"Fallback status "+code);
    Check(StegoDecoder.ExtractText(result.Text).Letters=="ЮЯЧРУБ"&&handler.Calls==1,"Verified fallback "+code);
}
foreach(string body in new[]{"not JSON","{}","{\"candidates\":[]}",EncodeResponse("1: Я взял шоколад.",AiProvider.Gemini)})
{
    var handler=new Stub((_,_)=>Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent(body)}));
    using var client=new HttpClient(handler);
    var result=await AiGenerator.GenerateAsync("Д","03.12",-14,gemini,client:client);
    Check(result.AiCount==0&&handler.Calls==2&&StegoDecoder.ExtractText(result.Text).Letters=="Д","Invalid response fallback");
}
using(var client=new HttpClient(new Stub((_,_)=>throw new HttpRequestException())))
    Check((await AiGenerator.GenerateAsync("Д","03.12",-14,gemini,client:client)).AiCount==0,"Network fallback");
using(var client=new HttpClient(new Stub((_,_)=>throw new TaskCanceledException())))
    Check((await AiGenerator.GenerateAsync("Д","03.12",-14,gemini,client:client)).AiCount==0,"Timeout fallback");
using(var cancel=new CancellationTokenSource())
using(var client=new HttpClient(new Stub(async (_,token)=>{cancel.Cancel();await Task.Delay(1000,token);return new HttpResponseMessage(HttpStatusCode.OK);})))
{
    try{await AiGenerator.GenerateAsync("Д","03.12",-14,gemini,cancellationToken:cancel.Token,client:client);throw new Exception("Cancellation ignored");}
    catch(OperationCanceledException){checks++;}
}
Console.WriteLine($"PASS: {checks} checks. C# core; HTTP responses simulated.");
sealed class Stub(Func<HttpRequestMessage,CancellationToken,Task<HttpResponseMessage>> send):HttpMessageHandler
{
    public int Calls{get;private set;}
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token){Calls++;return send(request,token);}
}
