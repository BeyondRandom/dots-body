using System;
using System.Threading.Tasks;
using Windows.Media.Ocr;
class OcrProbe {
    static void Main(){Console.WriteLine("Maximum: "+OcrEngine.MaxImageDimension);foreach(var language in OcrEngine.AvailableRecognizerLanguages)Console.WriteLine(language.LanguageTag);}
}
