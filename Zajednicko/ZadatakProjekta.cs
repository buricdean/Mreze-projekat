using System;

namespace Zajednicko
{
    // Klasa mora biti [Serializable] da bi mogla da se šalje preko mreže
    [Serializable]
    public class ZadatakProjekta
    {
        public string Naziv { get; set; }
        public string Zaposleni { get; set; }
        public StatusZadatka Status { get; set; }
        public DateTime Rok { get; set; }
        public int Prioritet { get; set; }
        public string Komentar { get; set; }

        public ZadatakProjekta(string naziv, string zaposleni, DateTime rok, int prioritet)
        {
            Naziv = naziv;
            Zaposleni = zaposleni;
            Rok = rok;
            Prioritet = prioritet;
            Status = StatusZadatka.NaCekanju; // zadatak je na početku "Na čekanju"
            Komentar = "";
        }

        // Vraća status u obliku pogodnom za ispis
        public string StatusTekst()
        {
            if (Status == StatusZadatka.UToku)
                return "U toku";
            if (Status == StatusZadatka.Zavrsen)
                return "Završen";
            return "Na čekanju";
        }
    }
}
