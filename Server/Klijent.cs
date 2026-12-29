using System.Net.Sockets;

namespace Server
{
    // Informacije koje server čuva za svakog povezanog klijenta
    class Klijent
    {
        public Socket Uticnica { get; set; }
        public string Adresa { get; set; }
        public string Tip { get; set; }            // "MENADZER" ili "ZAPOSLENI"
        public string KorisnickoIme { get; set; }
        public bool SaljeZadatak { get; set; }     // true ako je sljedeća poruka objekat ZadatakProjekta

        public Klijent(Socket uticnica)
        {
            Uticnica = uticnica;
            Adresa = uticnica.RemoteEndPoint.ToString();
            Tip = "";
            KorisnickoIme = "";
            SaljeZadatak = false;
        }
    }
}
