using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Runtime.Serialization.Formatters.Binary;
using System.Text;
using Zajednicko;

namespace Server
{
    class Program
    {
        const int UDP_PORT = 50000;
        const int TCP_PORT = 51000;
        const int VELICINA_BAFERA = 8192;

        // Ključ je korisničko ime menadžera, a vrijednost je lista njegovih zadataka
        static Dictionary<string, List<ZadatakProjekta>> zadaci = new Dictionary<string, List<ZadatakProjekta>>();

        // Korisnička imena prijavljenih zaposlenih
        static List<string> zaposleni = new List<string>();

        // Klijenti koji su trenutno povezani preko TCP-a
        static List<Klijent> klijenti = new List<Klijent>();

        static void Main(string[] args)
        {
            Console.OutputEncoding = Encoding.UTF8;

            // UDP utičnica za prijavu i preuzimanje informacija
            Socket udpSocket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
            // TCP utičnica za prijem novih konekcija
            Socket listenSocket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);

            try
            {
                udpSocket.Bind(new IPEndPoint(IPAddress.Any, UDP_PORT));
                udpSocket.Blocking = false;

                listenSocket.Bind(new IPEndPoint(IPAddress.Any, TCP_PORT));
                listenSocket.Listen(10);
                listenSocket.Blocking = false;
            }
            catch (SocketException ex)
            {
                Console.WriteLine("Greška pri pokretanju servera: " + ex.Message);
                return;
            }

            Console.WriteLine("Server je pokrenut.");
            Console.WriteLine("UDP utičnica: " + udpSocket.LocalEndPoint);
            Console.WriteLine("TCP utičnica: " + listenSocket.LocalEndPoint);
            Console.WriteLine("Pritisnite Esc za kraj rada servera.\n");

            while (true)
            {
                // Liste se prave ponovo u svakoj iteraciji, jer Select u njima
                // ostavlja samo utičnice na kojima se nešto desilo
                List<Socket> checkRead = new List<Socket>();
                List<Socket> checkError = new List<Socket>();

                checkRead.Add(udpSocket);
                checkRead.Add(listenSocket);
                checkError.Add(udpSocket);
                checkError.Add(listenSocket);

                foreach (Klijent k in klijenti)
                {
                    checkRead.Add(k.Uticnica);
                    checkError.Add(k.Uticnica);
                }

                try
                {
                    Socket.Select(checkRead, null, checkError, 1000000); // čekamo do 1 sekunde
                }
                catch (SocketException ex)
                {
                    Console.WriteLine("Greška u funkciji Select: " + ex.Message);
                    break;
                }

                // Provjera da li je pritisnut taster Esc
                if (Console.KeyAvailable && Console.ReadKey(true).Key == ConsoleKey.Escape)
                    break;

                if (checkError.Contains(udpSocket) || checkError.Contains(listenSocket))
                {
                    Console.WriteLine("Greška na serverskoj utičnici.");
                    break;
                }

                foreach (Socket s in checkError)
                {
                    UkloniKlijenta(NadjiKlijenta(s));
                    checkRead.Remove(s);
                }

                foreach (Socket s in checkRead)
                {
                    if (s == udpSocket)
                        ObradiUdpPoruku(udpSocket);
                    else if (s == listenSocket)
                        PrihvatiKlijenta(listenSocket);
                    else
                        ObradiTcpPoruku(NadjiKlijenta(s));
                }
            }

            // Zatvaranje svih utičnica
            foreach (Klijent k in klijenti)
                k.Uticnica.Close();
            listenSocket.Close();
            udpSocket.Close();
            Console.WriteLine("Server je završio sa radom.");
        }

        // ---------------------------- UDP ----------------------------

        static void ObradiUdpPoruku(Socket udpSocket)
        {
            byte[] buffer = new byte[VELICINA_BAFERA];
            EndPoint posiljalac = new IPEndPoint(IPAddress.Any, 0);

            try
            {
                int brojBajtova = udpSocket.ReceiveFrom(buffer, ref posiljalac);
                string poruka = Encoding.UTF8.GetString(buffer, 0, brojBajtova);
                Console.WriteLine("[UDP] " + posiljalac + " -> " + poruka);

                // Poruke su u formatu "TIP:korisnicko ime"
                string[] dijelovi = poruka.Split(':');
                if (dijelovi.Length != 2 || dijelovi[1] == "")
                {
                    udpSocket.SendTo(Encoding.UTF8.GetBytes("GRESKA"), posiljalac);
                    return;
                }

                string ime = dijelovi[1];

                if (dijelovi[0] == "MENADZER")
                {
                    // Pri prvoj prijavi menadžer dobija praznu listu zadataka
                    if (!zadaci.ContainsKey(ime))
                        zadaci.Add(ime, new List<ZadatakProjekta>());

                    udpSocket.SendTo(Encoding.UTF8.GetBytes(TcpInformacije(posiljalac)), posiljalac);
                }
                else if (dijelovi[0] == "ZAPOSLENI")
                {
                    if (!zaposleni.Contains(ime))
                        zaposleni.Add(ime);

                    udpSocket.SendTo(Encoding.UTF8.GetBytes(TcpInformacije(posiljalac)), posiljalac);
                }
                else if (dijelovi[0] == "ZADACI")
                {
                    udpSocket.SendTo(Serijalizuj(ZadaciZaMenadzera(ime)), posiljalac);
                }
                else
                {
                    udpSocket.SendTo(Encoding.UTF8.GetBytes("GRESKA"), posiljalac);
                }
            }
            catch (SocketException ex)
            {
                Console.WriteLine("[UDP] Greška: " + ex.Message);
            }
        }

        // Vraća IP adresu i port TCP utičnice u formatu "adresa:port"
        static string TcpInformacije(EndPoint posiljalac)
        {
            // Klijent sa istog računara
            if (IPAddress.IsLoopback(((IPEndPoint)posiljalac).Address))
                return "127.0.0.1:" + TCP_PORT;

            // Klijent sa drugog računara dobija IPv4 adresu servera
            IPAddress[] adrese = Dns.GetHostAddresses(Dns.GetHostName());
            foreach (IPAddress adresa in adrese)
            {
                if (adresa.AddressFamily == AddressFamily.InterNetwork)
                    return adresa + ":" + TCP_PORT;
            }
            return "127.0.0.1:" + TCP_PORT;
        }

        // Zadaci koji su "U toku" i završeni zadaci koji imaju komentar
        static List<ZadatakProjekta> ZadaciZaMenadzera(string ime)
        {
            List<ZadatakProjekta> rezultat = new List<ZadatakProjekta>();
            if (!zadaci.ContainsKey(ime))
                return rezultat;

            foreach (ZadatakProjekta z in zadaci[ime])
            {
                if (z.Status == StatusZadatka.UToku)
                    rezultat.Add(z);
                else if (z.Status == StatusZadatka.Zavrsen && z.Komentar != "")
                    rezultat.Add(z);
            }
            return rezultat;
        }

        // ---------------------------- TCP ----------------------------

        static void PrihvatiKlijenta(Socket listenSocket)
        {
            try
            {
                Socket acceptedSocket = listenSocket.Accept();
                acceptedSocket.Blocking = false;

                Klijent k = new Klijent(acceptedSocket);
                klijenti.Add(k);
                Console.WriteLine("[TCP] Povezan klijent " + k.Adresa + ", ukupno povezanih: " + klijenti.Count);
            }
            catch (SocketException ex)
            {
                Console.WriteLine("[TCP] Greška pri prihvatanju konekcije: " + ex.Message);
            }
        }

        static void ObradiTcpPoruku(Klijent k)
        {
            byte[] buffer = new byte[VELICINA_BAFERA];

            try
            {
                int brojBajtova = k.Uticnica.Receive(buffer);

                // 0 bajtova znači da je klijent zatvorio konekciju
                if (brojBajtova == 0)
                {
                    UkloniKlijenta(k);
                    return;
                }

                // Poslije poruke "DODAJ" menadžer šalje objekat klase ZadatakProjekta
                if (k.SaljeZadatak)
                {
                    k.SaljeZadatak = false;
                    PosaljiTekst(k, DodajZadatak(k, buffer, brojBajtova));
                    return;
                }

                string poruka = Encoding.UTF8.GetString(buffer, 0, brojBajtova);
                Console.WriteLine("[TCP] " + k.Adresa + " " + k.KorisnickoIme + " -> " + poruka);

                if (k.Tip == "")
                    PosaljiTekst(k, PoveziIme(k, poruka));
                else if (k.Tip == "MENADZER")
                    ObradiMenadzera(k, poruka);
                else
                    ObradiZaposlenog(k, poruka);
            }
            catch (SocketException ex)
            {
                Console.WriteLine("[TCP] Greška: " + ex.Message);
                UkloniKlijenta(k);
            }
        }

        // Prva TCP poruka govori serveru koji je klijent na toj konekciji
        static string PoveziIme(Klijent k, string poruka)
        {
            string[] dijelovi = poruka.Split(':');

            if (dijelovi.Length == 2)
            {
                bool menadzer = dijelovi[0] == "MENADZER" && zadaci.ContainsKey(dijelovi[1]);
                bool radnik = dijelovi[0] == "ZAPOSLENI" && zaposleni.Contains(dijelovi[1]);

                if (menadzer || radnik)
                {
                    k.Tip = dijelovi[0];
                    k.KorisnickoIme = dijelovi[1];
                    return "OK";
                }
            }
            return "Korisnik nije prijavljen na server.";
        }

        // ------------------------- Menadžer --------------------------

        static void ObradiMenadzera(Klijent k, string poruka)
        {
            if (poruka == "DODAJ")
            {
                k.SaljeZadatak = true;
                PosaljiTekst(k, "OK");
                return;
            }

            // Promjena roka: "[nazivZadatka]:[novi rok]"
            PosaljiTekst(k, PromijeniRok(k, poruka));
        }

        static string DodajZadatak(Klijent k, byte[] buffer, int brojBajtova)
        {
            ZadatakProjekta novi;
            try
            {
                using (MemoryStream ms = new MemoryStream(buffer, 0, brojBajtova))
                {
                    BinaryFormatter bf = new BinaryFormatter();
                    novi = (ZadatakProjekta)bf.Deserialize(ms);
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine("[TCP] Zadatak nije ispravno primljen: " + ex.Message);
                return "Greška: zadatak nije ispravno primljen.";
            }

            // Zaposleni šalje samo naziv zadatka, zato naziv mora biti jedinstven
            foreach (List<ZadatakProjekta> lista in zadaci.Values)
            {
                foreach (ZadatakProjekta z in lista)
                {
                    if (z.Naziv == novi.Naziv)
                        return "Greška: zadatak sa tim nazivom već postoji.";
                }
            }

            novi.Status = StatusZadatka.NaCekanju;
            zadaci[k.KorisnickoIme].Add(novi);
            Console.WriteLine("[TCP] Menadžer " + k.KorisnickoIme + " je dodao zadatak " + novi.Naziv);
            return "Zadatak je dodat.";
        }

        static string PromijeniRok(Klijent k, string poruka)
        {
            string[] dijelovi = poruka.Split(':');
            DateTime noviRok;

            if (dijelovi.Length != 2 || !DateTime.TryParseExact(dijelovi[1], "dd.MM.yyyy",
                CultureInfo.InvariantCulture, DateTimeStyles.None, out noviRok))
                return "Greška: poruka nije u formatu [nazivZadatka]:[novi rok].";

            foreach (ZadatakProjekta z in zadaci[k.KorisnickoIme])
            {
                if (z.Naziv == dijelovi[0])
                {
                    z.Rok = noviRok;
                    return "Rok je promijenjen.";
                }
            }
            return "Greška: nemate zadatak sa tim nazivom.";
        }

        // ------------------------- Zaposleni -------------------------

        static void ObradiZaposlenog(Klijent k, string poruka)
        {
            if (poruka == "LISTA")
            {
                PosaljiListu(k, ZadaciZaZaposlenog(k.KorisnickoIme));
                return;
            }

            // "[naziv zadatka]", "[naziv zadatka]:Završen" ili "[naziv zadatka]:Završen:[komentar]"
            // Dijelimo na najviše 3 dijela, jer i komentar može da sadrži dvotačku
            string[] dijelovi = poruka.Split(new char[] { ':' }, 3);
            ZadatakProjekta zadatak = NadjiZadatak(k.KorisnickoIme, dijelovi[0]);

            if (zadatak == null)
                PosaljiTekst(k, "Greška: nije vam dodijeljen zadatak sa tim nazivom.");
            else if (dijelovi.Length == 1)
                PosaljiTekst(k, PreuzmiZadatak(zadatak));
            else if (dijelovi[1] == "Završen")
                PosaljiTekst(k, ZavrsiZadatak(zadatak, dijelovi));
            else
                PosaljiTekst(k, "Greška: nepoznata poruka.");
        }

        static string PreuzmiZadatak(ZadatakProjekta zadatak)
        {
            if (zadatak.Status != StatusZadatka.NaCekanju)
                return "Greška: zadatak je već u statusu \"" + zadatak.StatusTekst() + "\".";

            zadatak.Status = StatusZadatka.UToku;
            return "Zadatak je sada u toku.";
        }

        static string ZavrsiZadatak(ZadatakProjekta zadatak, string[] dijelovi)
        {
            if (zadatak.Status != StatusZadatka.UToku)
                return "Greška: zadatak nije u toku.";

            zadatak.Status = StatusZadatka.Zavrsen;
            if (dijelovi.Length == 3)
                zadatak.Komentar = dijelovi[2];
            return "Zadatak je završen.";
        }

        // Svi zadaci zaposlenog koji nisu završeni
        static List<ZadatakProjekta> ZadaciZaZaposlenog(string ime)
        {
            List<ZadatakProjekta> rezultat = new List<ZadatakProjekta>();
            foreach (List<ZadatakProjekta> lista in zadaci.Values)
            {
                foreach (ZadatakProjekta z in lista)
                {
                    if (z.Zaposleni == ime && z.Status != StatusZadatka.Zavrsen)
                        rezultat.Add(z);
                }
            }
            return rezultat;
        }

        static ZadatakProjekta NadjiZadatak(string ime, string naziv)
        {
            foreach (List<ZadatakProjekta> lista in zadaci.Values)
            {
                foreach (ZadatakProjekta z in lista)
                {
                    if (z.Zaposleni == ime && z.Naziv == naziv)
                        return z;
                }
            }
            return null;
        }

        // ---------------------- Pomoćne funkcije ----------------------

        static Klijent NadjiKlijenta(Socket s)
        {
            foreach (Klijent k in klijenti)
            {
                if (k.Uticnica == s)
                    return k;
            }
            return null;
        }

        static void UkloniKlijenta(Klijent k)
        {
            k.Uticnica.Close();
            klijenti.Remove(k);
            Console.WriteLine("[TCP] Klijent " + k.Adresa + " " + k.KorisnickoIme + " je prekinuo vezu, ukupno povezanih: " + klijenti.Count);
        }

        static void PosaljiTekst(Klijent k, string tekst)
        {
            k.Uticnica.Send(Encoding.UTF8.GetBytes(tekst));
        }

        // Prvo šaljemo dužinu liste u bajtovima (4 bajta), pa zatim samu listu,
        // da bi klijent znao koliko podataka treba da primi
        static void PosaljiListu(Klijent k, List<ZadatakProjekta> lista)
        {
            byte[] podaci = Serijalizuj(lista);
            k.Uticnica.Send(BitConverter.GetBytes(podaci.Length));
            k.Uticnica.Send(podaci);
        }

        static byte[] Serijalizuj(List<ZadatakProjekta> lista)
        {
            using (MemoryStream ms = new MemoryStream())
            {
                BinaryFormatter bf = new BinaryFormatter();
                bf.Serialize(ms, lista);
                return ms.ToArray();
            }
        }
    }
}
