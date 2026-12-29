using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Runtime.Serialization.Formatters.Binary;
using System.Text;
using Zajednicko;

namespace Menadzer
{
    class Program
    {
        const string SERVER_IP = "127.0.0.1"; // za rad na dva računara upisati IP adresu servera
        const int UDP_PORT = 50000;

        static Socket udpSocket;
        static Socket tcpSocket;
        static IPEndPoint serverUdp = new IPEndPoint(IPAddress.Parse(SERVER_IP), UDP_PORT);
        static string korisnickoIme;

        static void Main(string[] args)
        {
            Console.OutputEncoding = Encoding.UTF8;

            // Ako se na istom računaru pokreće više menadžera, svaki dobija svoj broj
            // kao argument, da bi imao svoj fajl sa korisničkim imenom
            string fajl = "menadzer.txt";
            if (args.Length > 0)
                fajl = "menadzer" + args[0] + ".txt";

            korisnickoIme = UcitajKorisnickoIme(fajl);
            Console.WriteLine("Menadžer: " + korisnickoIme);

            udpSocket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
            udpSocket.ReceiveTimeout = 5000; // na odgovor čekamo najviše 5 sekundi
            tcpSocket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);

            try
            {
                if (PoveziSeSaServerom())
                    Meni();
            }
            catch (SocketException ex)
            {
                Console.WriteLine("Greška u komunikaciji sa serverom: " + ex.Message);
            }

            tcpSocket.Close();
            udpSocket.Close();
            Console.WriteLine("Pritisnite Enter za izlaz.");
            Console.ReadLine();
        }

        // Pri prvom pokretanju ime se unosi i čuva u fajlu, a kasnije se samo čita
        static string UcitajKorisnickoIme(string fajl)
        {
            if (File.Exists(fajl))
                return File.ReadAllText(fajl);

            string ime = UnesiTekst("Unesite korisničko ime: ");
            File.WriteAllText(fajl, ime);
            return ime;
        }

        static bool PoveziSeSaServerom()
        {
            // Prijava preko UDP-a
            string prijava = "MENADZER:" + korisnickoIme;
            udpSocket.SendTo(Encoding.UTF8.GetBytes(prijava), serverUdp);

            byte[] buffer = new byte[1024];
            EndPoint posiljalac = new IPEndPoint(IPAddress.Any, 0);
            int brojBajtova = udpSocket.ReceiveFrom(buffer, ref posiljalac);
            string odgovor = Encoding.UTF8.GetString(buffer, 0, brojBajtova);

            // Odgovor servera je u formatu "adresa:port"
            string[] dijelovi = odgovor.Split(':');
            if (dijelovi.Length != 2)
            {
                Console.WriteLine("Prijava nije uspjela.");
                return false;
            }
            Console.WriteLine("Prijava je uspjela. TCP utičnica servera: " + odgovor);

            // Uspostavljanje TCP konekcije
            tcpSocket.Connect(new IPEndPoint(IPAddress.Parse(dijelovi[0]), int.Parse(dijelovi[1])));

            // Serveru javljamo ko je na ovoj konekciji
            odgovor = PosaljiPoruku(prijava);
            if (odgovor != "OK")
            {
                Console.WriteLine(odgovor);
                return false;
            }
            return true;
        }

        static void Meni()
        {
            while (true)
            {
                Console.WriteLine("\n1 - Dodaj zadatak");
                Console.WriteLine("2 - Prikaži zadatke");
                Console.WriteLine("3 - Promijeni rok zadatka");
                Console.WriteLine("0 - Kraj");
                Console.Write("Izbor: ");
                string izbor = Console.ReadLine();

                if (izbor == "1")
                    DodajZadatak();
                else if (izbor == "2")
                    PrikaziZadatke();
                else if (izbor == "3")
                    PromijeniRok();
                else if (izbor == "0" || izbor == null)
                    break;
                else
                    Console.WriteLine("Nepoznata opcija.");
            }
            tcpSocket.Shutdown(SocketShutdown.Both);
        }

        static void DodajZadatak()
        {
            string naziv = UnesiTekst("Naziv zadatka: ");
            if (naziv == "LISTA")
            {
                Console.WriteLine("Naziv LISTA je rezervisan za poruku zaposlenog.");
                return;
            }
            string zaposleni = UnesiTekst("Korisničko ime zaposlenog: ");
            DateTime rok = UnesiDatum("Rok (dd.MM.yyyy): ");

            int prioritet;
            Console.Write("Prioritet (cijeli broj): ");
            while (!int.TryParse(Console.ReadLine(), out prioritet))
                Console.Write("Neispravan unos, prioritet mora biti cijeli broj: ");

            ZadatakProjekta zadatak = new ZadatakProjekta(naziv, zaposleni, rok, prioritet);

            // Prvo najavljujemo da šaljemo zadatak, pa zatim šaljemo objekat
            string odgovor = PosaljiPoruku("DODAJ");
            if (odgovor != "OK")
            {
                Console.WriteLine(odgovor);
                return;
            }

            using (MemoryStream ms = new MemoryStream())
            {
                BinaryFormatter bf = new BinaryFormatter();
                bf.Serialize(ms, zadatak);
                tcpSocket.Send(ms.ToArray());
            }
            Console.WriteLine(PrimiPoruku());
        }

        static void PrikaziZadatke()
        {
            // Zadaci se traže i dobijaju preko UDP-a
            udpSocket.SendTo(Encoding.UTF8.GetBytes("ZADACI:" + korisnickoIme), serverUdp);

            byte[] buffer = new byte[65535];
            EndPoint posiljalac = new IPEndPoint(IPAddress.Any, 0);
            int brojBajtova = udpSocket.ReceiveFrom(buffer, ref posiljalac);

            List<ZadatakProjekta> lista;
            using (MemoryStream ms = new MemoryStream(buffer, 0, brojBajtova))
            {
                BinaryFormatter bf = new BinaryFormatter();
                lista = (List<ZadatakProjekta>)bf.Deserialize(ms);
            }

            Console.WriteLine("\nZadaci koji su u toku:");
            Console.WriteLine("{0,-20} {1,-15} {2,-12} {3,-10}", "Naziv", "Zaposleni", "Rok", "Prioritet");
            foreach (ZadatakProjekta z in lista)
            {
                if (z.Status != StatusZadatka.UToku)
                    continue;

                // Posebno naglašavamo zadatke kojima rok ističe za dan ili dva
                int brojDana = (z.Rok.Date - DateTime.Today).Days;
                string upozorenje = "";
                if (brojDana == 1 || brojDana == 2)
                {
                    upozorenje = "!!! USKORO ISTIČE ROK, dana do isteka: " + brojDana;
                    Console.ForegroundColor = ConsoleColor.Red;
                }

                Console.WriteLine("{0,-20} {1,-15} {2,-12} {3,-10} {4}", z.Naziv, z.Zaposleni,
                    z.Rok.ToString("dd.MM.yyyy"), z.Prioritet, upozorenje);
                Console.ResetColor();
            }

            Console.WriteLine("\nZavršeni zadaci sa komentarom:");
            foreach (ZadatakProjekta z in lista)
            {
                if (z.Status == StatusZadatka.Zavrsen)
                    Console.WriteLine("Naziv: {0}, zaposleni: {1}, komentar: {2}", z.Naziv, z.Zaposleni, z.Komentar);
            }
        }

        static void PromijeniRok()
        {
            string naziv = UnesiTekst("Naziv zadatka: ");
            DateTime rok = UnesiDatum("Novi rok (dd.MM.yyyy): ");

            // Poruka je u formatu "[nazivZadatka]:[novi rok]"
            Console.WriteLine(PosaljiPoruku(naziv + ":" + rok.ToString("dd.MM.yyyy")));
        }

        // ---------------------- Pomoćne funkcije ----------------------

        // Šalje tekst preko TCP-a i vraća odgovor servera
        static string PosaljiPoruku(string poruka)
        {
            tcpSocket.Send(Encoding.UTF8.GetBytes(poruka));
            return PrimiPoruku();
        }

        static string PrimiPoruku()
        {
            byte[] buffer = new byte[1024];
            int brojBajtova = tcpSocket.Receive(buffer);
            if (brojBajtova == 0)
                throw new SocketException((int)SocketError.ConnectionReset); // server je zatvorio vezu
            return Encoding.UTF8.GetString(buffer, 0, brojBajtova);
        }

        // Dvotačka nije dozvoljena jer razdvaja dijelove poruke
        static string UnesiTekst(string opis)
        {
            Console.Write(opis);
            string tekst = Console.ReadLine().Trim();
            while (tekst == "" || tekst.Contains(":"))
            {
                Console.Write("Unos ne smije biti prazan niti sadržati dvotačku. " + opis);
                tekst = Console.ReadLine().Trim();
            }
            return tekst;
        }

        static DateTime UnesiDatum(string opis)
        {
            DateTime datum;
            Console.Write(opis);
            while (!DateTime.TryParseExact(Console.ReadLine(), "dd.MM.yyyy",
                CultureInfo.InvariantCulture, DateTimeStyles.None, out datum))
                Console.Write("Neispravan datum. " + opis);
            return datum;
        }
    }
}
