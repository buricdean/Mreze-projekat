using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Runtime.Serialization.Formatters.Binary;
using System.Text;
using Zajednicko;

namespace Zaposleni
{
    class Program
    {
        const string SERVER_IP = "127.0.0.1"; // za rad na dva računara upisati IP adresu servera
        const int UDP_PORT = 50000;

        static Socket tcpSocket;
        static string korisnickoIme;

        static void Main(string[] args)
        {
            Console.OutputEncoding = Encoding.UTF8;

            // Ako se na istom računaru pokreće više zaposlenih, svaki dobija svoj broj
            // kao argument, da bi imao svoj fajl sa korisničkim imenom
            string fajl = "zaposleni.txt";
            if (args.Length > 0)
                fajl = "zaposleni" + args[0] + ".txt";

            korisnickoIme = UcitajKorisnickoIme(fajl);
            Console.WriteLine("Zaposleni: " + korisnickoIme);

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
            Socket udpSocket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
            udpSocket.ReceiveTimeout = 5000; // na odgovor čekamo najviše 5 sekundi
            string prijava = "ZAPOSLENI:" + korisnickoIme;
            udpSocket.SendTo(Encoding.UTF8.GetBytes(prijava), new IPEndPoint(IPAddress.Parse(SERVER_IP), UDP_PORT));

            byte[] buffer = new byte[1024];
            EndPoint posiljalac = new IPEndPoint(IPAddress.Any, 0);
            int brojBajtova = udpSocket.ReceiveFrom(buffer, ref posiljalac);
            string odgovor = Encoding.UTF8.GetString(buffer, 0, brojBajtova);
            udpSocket.Close();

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
                Console.WriteLine("\n1 - Prikaži moje zadatke");
                Console.WriteLine("2 - Preuzmi zadatak");
                Console.WriteLine("3 - Završi zadatak");
                Console.WriteLine("0 - Kraj");
                Console.Write("Izbor: ");
                string izbor = Console.ReadLine();

                if (izbor == "1")
                    PrikaziZadatke();
                else if (izbor == "2")
                    PreuzmiZadatak();
                else if (izbor == "3")
                    ZavrsiZadatak();
                else if (izbor == "0" || izbor == null)
                    break;
                else
                    Console.WriteLine("Nepoznata opcija.");
            }
            tcpSocket.Shutdown(SocketShutdown.Both);
        }

        static void PrikaziZadatke()
        {
            tcpSocket.Send(Encoding.UTF8.GetBytes("LISTA"));

            // Server prvo šalje dužinu liste (4 bajta), pa zatim listu
            int duzina = BitConverter.ToInt32(PrimiBajtove(4), 0);
            byte[] podaci = PrimiBajtove(duzina);

            List<ZadatakProjekta> lista;
            using (MemoryStream ms = new MemoryStream(podaci))
            {
                BinaryFormatter bf = new BinaryFormatter();
                lista = (List<ZadatakProjekta>)bf.Deserialize(ms);
            }

            // Sortiranje od najbližeg ka najudaljenijem roku
            lista.Sort((a, b) => a.Rok.CompareTo(b.Rok));

            Console.WriteLine("\n{0,-20} {1,-12} {2,-10} {3,-12}", "Naziv", "Rok", "Prioritet", "Status");
            foreach (ZadatakProjekta z in lista)
            {
                Console.WriteLine("{0,-20} {1,-12} {2,-10} {3,-12}", z.Naziv,
                    z.Rok.ToString("dd.MM.yyyy"), z.Prioritet, z.StatusTekst());
            }
        }

        static void PreuzmiZadatak()
        {
            // Server očekuje samo naziv zadatka
            Console.WriteLine(PosaljiPoruku(UnesiTekst("Naziv zadatka: ")));
        }

        static void ZavrsiZadatak()
        {
            string poruka = UnesiTekst("Naziv zadatka: ") + ":Završen";

            // Komentar nije obavezan, a ako postoji dodaje se na kraj poruke
            Console.Write("Komentar (Enter ako nema komentara): ");
            string komentar = Console.ReadLine().Trim();
            if (komentar != "")
                poruka = poruka + ":" + komentar;

            Console.WriteLine(PosaljiPoruku(poruka));
        }

        // ---------------------- Pomoćne funkcije ----------------------

        // Šalje tekst preko TCP-a i vraća odgovor servera
        static string PosaljiPoruku(string poruka)
        {
            tcpSocket.Send(Encoding.UTF8.GetBytes(poruka));

            byte[] buffer = new byte[1024];
            int brojBajtova = tcpSocket.Receive(buffer);
            if (brojBajtova == 0)
                throw new SocketException((int)SocketError.ConnectionReset); // server je zatvorio vezu
            return Encoding.UTF8.GetString(buffer, 0, brojBajtova);
        }

        // Jedan poziv Receive ne mora da primi sve podatke, zato primamo u petlji
        static byte[] PrimiBajtove(int duzina)
        {
            byte[] buffer = new byte[duzina];
            int primljeno = 0;
            while (primljeno < duzina)
            {
                int brojBajtova = tcpSocket.Receive(buffer, primljeno, duzina - primljeno, SocketFlags.None);
                if (brojBajtova == 0)
                    throw new SocketException((int)SocketError.ConnectionReset); // server je zatvorio vezu
                primljeno += brojBajtova;
            }
            return buffer;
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
    }
}
