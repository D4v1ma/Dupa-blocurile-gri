using System.Collections.Generic;

namespace Brasov.Content
{
    /// <summary>
    /// Every story conversation, written side by side in English and Romanian.
    /// Actions understood by the game host: money:+N, give:item, take:item, unlock:contact, rel:npc:+N,
    /// path:legit|dark, bill:maintenance:N, respect:gang:+N, offer:job, mark:sites, set:flag, clear:flag.
    /// </summary>
    public static class StoryDialogues
    {
        public static Dictionary<string, DialogueTree> Build()
        {
            var d = new Dictionary<string, DialogueTree>();
            void Add(DialogueBuilder b) { var t = b.Build(); d[t.id] = t; }

            // ============================================================ Chapter 1: The Return
            Add(new DialogueBuilder("ch1_mama_arrival", true)
                .Line("mama", "Did you arrive? Was the train on time? It's never on time.", "Ai ajuns? A venit trenul la timp? Nu vine niciodată la timp.")
                .Line("player", "I'm at the station, Mum. Only forty minutes late.", "Sunt în gară, mamă. Doar patruzeci de minute întârziere.")
                .Line("mama", "Take bus 4 to Livada Poștei, then the 2 to Răcădău. Or a taxi — but call Taxi Cerbul Galben, don't get in with the ones waiting outside the station, they charge you like a tourist.",
                              "Ia autobuzul 4 până la Livada Poștei, apoi 2 spre Răcădău. Sau un taxi — dar sună la Taxi Cerbul Galben, nu te urca la cei care așteaptă în fața gării, te taxează ca pe turiști.")
                .Opt("I'll take the bus.", "Iau autobuzul.", "bus")
                .Opt("I'll walk. I want to see the city.", "Merg pe jos. Vreau să văd orașul.", "walk")
                .Node("bus", "mama", "Buy the ticket from the machine, they check now!", "Ia-ți bilet de la automat, acum controlează!").Goto("end")
                .Node("walk", "mama", "On foot? It's an hour! ...Well, you always did what you wanted.", "Pe jos? E o oră! ...Mă rog, mereu ai făcut ce-ai vrut.").Goto("end")
                .Node("end", "mama", "Nea Costel is waiting for you in front of the block, and Viorica has the keys. And call me tonight!",
                                     "Nea Costel te așteaptă în fața blocului, iar cheile sunt la Viorica. Și sună-mă diseară!").End());

            Add(new DialogueBuilder("ch1_costel")
                .Line("costel", "Well, look who's back! I'd know that walk anywhere. You used to steal cherries from the tree behind the block.",
                                "Ia uite cine s-a întors! Te-aș recunoaște după mers oriunde. Furai cireșe din pomul din spatele blocului.")
                .Line("player", "Nea Costel! You haven't changed at all.", "Nea Costel! Nu v-ați schimbat deloc.")
                .Line("costel", "I haven't. Everything else has. Look over there — where the field was, ten floors. Where the garages were, \"Luxury Residence\". Luxury, next to the bins!",
                                "Eu nu. Restul, da. Uită-te acolo — unde era câmpul, zece etaje. Unde erau garajele, „Luxury Residence”. Luxury, lângă tomberoane!")
                .Opt("The city is growing. That's good, isn't it?", "Orașul crește. E bine, nu?", "grow")
                .Opt("Where's the cherry tree?", "Unde e cireșul?", "tree")
                .Node("grow", "costel", "Growing, yes. Like mushrooms after rain — fast, and nobody knows which ones are poisonous.",
                                        "Crește, da. Ca ciupercile după ploaie — repede, și nu știe nimeni care sunt otrăvitoare.").Goto("end")
                .Node("tree", "costel", "Cut down last spring. For parking spaces. Three cars live there now.",
                                        "Tăiat primăvara trecută. Pentru locuri de parcare. Acum stau trei mașini acolo.").Goto("end")
                .Node("end", "costel", "Go on up, Viorica is waiting with your grandmother's keys. And careful — she's also waiting with your grandmother's maintenance bill.",
                                       "Urcă, Viorica te așteaptă cu cheile bunicii. Și ai grijă — te așteaptă și cu întreținerea bunicii.")
                .Do("unlock:costel", "rel:costel:+5").End());

            Add(new DialogueBuilder("ch1_viorica")
                .Line("viorica", "So you're Doamna Elena's family. You have her eyes. And I hope her habit of paying on time.",
                                 "Deci tu ești din familia doamnei Elena. Ai ochii ei. Și sper că și obiceiul de a plăti la timp.")
                .Line("player", "Good evening, Doamna Viorica. I came for the keys.", "Bună seara, doamna Viorica. Am venit după chei.")
                .Line("viorica", "Here. Flat 14, fourth floor. The lift works on even days. Today is odd.",
                                 "Poftim. Apartamentul 14, etajul patru. Liftul merge în zilele cu soț. Azi e fără soț.").Do("give:cheie_casa")
                .Line("viorica", "There's also a small matter: 340 lei of maintenance from the last two months. Your grandmother — may she rest in peace — was in hospital.",
                                 "Mai e o mică problemă: 340 de lei întreținere pe ultimele două luni. Bunica dumitale — Dumnezeu s-o odihnească — era în spital.").Do("bill:maintenance:340")
                .Opt("I'll pay as soon as I find work.", "Plătesc imediat ce-mi găsesc de lucru.", "promise", "set:promised_pay", "rel:viorica:+5")
                .Opt("Can't the association wait a little?", "Nu poate aștepta asociația un pic?", "wait", "rel:viorica:-3")
                .Node("promise", "viorica", "Good. Work is easy to find if you're not choosy. Radu from your class works at the courier company — ask him.",
                                            "Bine. De muncă găsești ușor dacă nu stai să alegi. Radu, colegul tău, lucrează la firma de curierat — întreabă-l.").Goto("end")
                .Node("wait", "viorica", "The association has waited two months. The association is tired. By the 25th, please.",
                                         "Asociația a așteptat două luni. Asociația e obosită. Până pe 25, vă rog.").Goto("end")
                .Node("end", "viorica", "One more thing: no drilling on Sundays, no beating carpets on the balcony, and the bins are emptied on Tuesdays and Fridays. Welcome home.",
                                        "Încă ceva: nu se dă cu bormașina duminica, nu se bat covoarele pe balcon, iar gunoiul se ridică marțea și vinerea. Bine ai venit acasă.")
                .Do("unlock:viorica").End());

            // ============================================================ Chapter 2: The First Job
            Add(new DialogueBuilder("ch2_radu_call", true)
                .Line("radu", "Is it true? Mum says you're back! Mine, I mean — she heard it from yours.", "E adevărat? Mi-a zis mama că te-ai întors! A mea, adică — a auzit de la a ta.")
                .Line("player", "News travels fast in Răcădău.", "Veștile circulă repede în Răcădău.")
                .Line("radu", "Faster than the number 2 bus. Listen, are you looking for work? Brașov is full of jobs if you don't spend too long choosing: couriers, the pretzel bakery on Strada Lungă, the call centre, taxis...",
                              "Mai repede decât autobuzul 2. Auzi, cauți de lucru? Brașovul e plin de joburi dacă nu stai să alegi prea mult: curierat, covrigăria de pe Lungă, call-center, taxi...")
                .Opt("I'll take anything.", "Iau orice.", "any", "offer:courier")
                .Opt("Something with a car.", "Ceva cu mașina.", "car", "offer:taxi")
                .Opt("Something calm, indoors.", "Ceva liniștit, în interior.", "calm", "offer:call_center")
                .Node("any", "radu", "That's the spirit. Come to the RapidColet depot, I'll talk to my boss. Or open the Jobs app and pick for yourself.",
                                     "Așa da. Vino la depozitul RapidColet, vorbesc eu cu șeful. Sau deschide aplicația Joburi și alege singur.").Goto("end")
                .Node("car", "radu", "Then taxi or courier van. For both you need the B licence — you have it, right? Taxi Cerbul Galben hires all the time.",
                                     "Atunci taxi sau dubă de curierat. Pentru amândouă îți trebuie permisul B — îl ai, nu? Taxi Cerbul Galben angajează tot timpul.").Goto("end")
                .Node("calm", "radu", "The call centre at Bârsa Support, or the bakery. Less money, fewer nerves.",
                                      "Call-centerul de la Bârsa Support sau covrigăria. Bani mai puțini, nervi mai puțini.").Goto("end")
                .Node("end", "radu", "Whatever you choose: the first shift is the hardest. After that it's just hard.",
                                     "Orice alegi: prima tură e cea mai grea. După aia e doar grea.")
                .Do("unlock:radu", "rel:radu:+5").End());

            Add(new DialogueBuilder("ch2_mama_job", true)
                .Line("mama", "Hello? Tell me it's good news, my heart can't take anything else.", "Alo? Spune-mi că ai vești bune, nu mai rezistă inima mea la altceva.")
                .Line("player", "I finished my first shift. And I paid the maintenance.", "Am terminat prima tură. Și am plătit întreținerea.")
                .Line("mama", "Finally! Now Viorica will stop calling me. I'm proud of you, puiule.", "În sfârșit! Acum o să mă lase și Viorica în pace. Sunt mândră de tine, puiule.")
                .Line("mama", "I put a little money on your card. Don't argue. It's for food, not for beer.", "Ți-am pus niște bani pe card. Nu comenta. Sunt pentru mâncare, nu pentru bere.").Do("money:+200")
                .Opt("Thank you, Mum.", "Mulțumesc, mamă.", "thanks")
                .Opt("You didn't have to.", "Nu trebuia.", "must")
                .Node("thanks", "mama", "And when are you bringing someone home for me to meet?", "Și când îmi aduci pe cineva acasă să cunosc?")
                .Then("thanks2", "player", "Mum? Hello? You're breaking up...", "Mamă? Alo? Se întrerupe legătura...").End()
                .Node("must", "mama", "I'm your mother. I always have to.", "Sunt mama ta. Trebuie mereu.").Do("rel:mama:+5").End());

            // ============================================================ Chapter 3: The City Has Changed
            Add(new DialogueBuilder("ch3_costel")
                .Line("costel", "Sit down a minute. Count with me: one, two, three, four... five cranes. From this bench! When I was young you could see Tâmpa from here. Now I see Tâmpa View Residence.",
                                "Stai jos un minut. Numără cu mine: una, două, trei, patru... cinci macarale. De pe banca asta! Când eram tânăr vedeai Tâmpa de aici. Acum văd Tâmpa View Residence.")
                .Line("player", "Who's building all this?", "Cine construiește toate astea?")
                .Line("costel", "Firms with English names and Romanian owners. Some build nice things. Others build on anything green. Yesterday a young woman from the newspaper was asking the same thing.",
                                "Firme cu nume englezești și patroni români. Unele fac lucruri frumoase. Altele construiesc pe orice e verde. Ieri o tânără de la ziar întreba același lucru.")
                .Line("costel", "Ioana, from Ecoul Bârsei. I gave her your number. Don't look at me like that — you need the money.",
                                "Ioana, de la Ecoul Bârsei. I-am dat numărul tău. Nu te uita așa la mine — ai nevoie de bani.")
                .Do("rel:costel:+3").End());

            Add(new DialogueBuilder("ch3_ioana_call", true)
                .Line("ioana", "Hi, Ioana Marin from Ecoul Bârsei. Nea Costel says you know the neighbourhoods and you have time.",
                               "Bună, Ioana Marin, de la Ecoul Bârsei. Nea Costel zice că știi cartierele și ai timp.")
                .Line("player", "Nea Costel says a lot of things.", "Nea Costel zice multe.")
                .Line("ioana", "I hope this one is true. I'm writing about the new buildings — who builds them, where, with what permits. I need photos from the sites. Three, from different places.",
                               "Sper că asta e adevărat. Scriu despre blocurile noi — cine le construiește, unde, cu ce autorizații. Am nevoie de poze de pe șantiere. Trei, din locuri diferite.")
                .Opt("How much do you pay?", "Cât plătești?", "pay")
                .Opt("Why me?", "De ce eu?", "why")
                .Node("pay", "ioana", "150 lei a photo. The paper is poor but honest.", "150 de lei poza. Ziarul e sărac, dar cinstit.").Goto("end")
                .Node("why", "ioana", "Because the builders know my face. Nobody knows yours yet.", "Pentru că pe mine mă cunosc constructorii. Pe tine încă nu te știe nimeni.").Goto("end")
                .Node("end", "ioana", "Use your phone camera. The building sites are marked on your map. Bring the photos to the newsroom in Centrul Nou when you have three.",
                                      "Folosește camera telefonului. Șantierele sunt marcate pe hartă. Adu pozele la redacție, în Centrul Nou, când ai trei.")
                .Do("unlock:ioana", "mark:sites").End());

            Add(new DialogueBuilder("ch3_ioana_newsroom")
                .Line("ioana", "Let me see... good, good. This one is blurry, but it'll do.", "Ia să văd... bun, bun. Asta e mișcată, dar merge.")
                .Line("ioana", "Look at the banners on the fences. Different project names, but the same permit office and the same signature on all of them. And this one — Albu Imobiliare. Three projects in one year, all on green spaces.",
                               "Uită-te la bannerele de pe garduri. Nume diferite de proiecte, dar același birou de autorizații și aceeași semnătură pe toate. Și ăsta — Albu Imobiliare. Trei proiecte într-un an, toate pe spații verzi.")
                .Opt("Is that illegal?", "E ilegal?", "illegal")
                .Opt("Who is Albu?", "Cine e Albu?", "albu")
                .Node("illegal", "ioana", "Not by itself. But it's strange. And in my job, strange is where stories begin.",
                                          "Nu în sine. Dar e ciudat. Iar în meseria mea, ciudatul e locul unde încep poveștile.").Goto("end")
                .Node("albu", "ioana", "A man with a white Mercedes, a lot of friends at City Hall and no patience for questions.",
                                       "Un om cu un Mercedes alb, mulți prieteni la Primărie și nicio răbdare pentru întrebări.").Goto("end")
                .Node("end", "ioana", "Here's your money — 450 lei. Keep your eyes open. I'll call you.", "Uite banii tăi — 450 de lei. Ține ochii deschiși. Te sun eu.")
                .Do("money:+450", "rel:ioana:+10").End());

            // ============================================================ Chapter 4: Tâmpa
            Add(new DialogueBuilder("ch4_ioana_call", true)
                .Line("ioana", "Have you got time today? I want to see the city from above, from Tâmpa. I have a hunch.", "Ai timp azi? Vreau să văd orașul de sus, de pe Tâmpa. Am o bănuială.")
                .Line("player", "What kind of hunch?", "Ce fel de bănuială?")
                .Line("ioana", "The kind you can only check from 900 metres. Meet me at the cable car. Or walk up the serpentines, if you like suffering.",
                               "Genul pe care îl poți verifica doar de la 900 de metri. Ne vedem la telecabină. Sau urcă pe serpentine, dacă-ți place să suferi.").End());

            Add(new DialogueBuilder("ch4_ioana_base")
                .Line("ioana", "You came. Good. Up there, take a photo towards Răcădău — of the area behind your block.", "Ai venit. Bine. Sus, fă o poză spre Răcădău — spre zona din spatele blocului tău.")
                .Line("player", "Behind my block there's only a playground.", "În spatele blocului meu e doar un loc de joacă.")
                .Line("ioana", "Exactly. Let's see if it's still only a playground.", "Exact. Hai să vedem dacă mai e doar un loc de joacă.")
                .Opt("Let's take the cable car.", "Hai cu telecabina.", "cable")
                .Opt("Let's walk.", "Hai pe jos.", "walk")
                .Node("cable", "ioana", "Tickets are 25 lei. I'll pay for mine. See you at the top.", "Biletul e 25 de lei. Eu mi-l plătesc pe al meu. Ne vedem sus.").End()
                .Node("walk", "ioana", "Brave choice. Mind the roots, and the tourists coming down in flip-flops. I'll wait at the top.",
                                       "Ce curaj. Atenție la rădăcini și la turiștii care coboară în papuci. Te aștept sus.").End());

            Add(new DialogueBuilder("ch4_ioana_summit")
                .Line("ioana", "Look... there, between your blocks. See the fence? And the white site container?", "Uite... acolo, între blocurile voastre. Vezi gardul? Și containerul alb?")
                .Line("player", "That's the playground. Where I learned to ride a bike.", "Ăla e locul de joacă. Unde am învățat să merg pe bicicletă.")
                .Line("ioana", "Zoom in on the banner: \"ALBU IMOBILIARE — TÂMPA VIEW RESIDENCE. 10 floors. Coming soon\".",
                               "Mărește pe banner: „ALBU IMOBILIARE — TÂMPA VIEW RESIDENCE. 10 etaje. În curând”.")
                .Opt("They can't build on a playground!", "Nu pot construi pe un loc de joacă!", "cant")
                .Opt("Ten floors... our block will be in the shade all day.", "Zece etaje... blocul nostru o să stea în umbră toată ziua.", "shade")
                .Node("cant", "ioana", "They can, if someone at City Hall says that on paper it isn't a playground.",
                                       "Pot, dacă cineva de la Primărie zice că pe hârtie nu e loc de joacă.").Goto("end")
                .Node("shade", "ioana", "And the land will be worth millions. Somebody has already done the maths.",
                                        "Iar terenul o să valoreze milioane. Cineva a făcut deja socoteala.").Goto("end")
                .Node("end", "ioana", "Talk to your neighbours. A developer this sure of himself usually comes with an offer. Find out what it is.",
                                      "Vorbește cu vecinii tăi. Un dezvoltator atât de sigur pe el vine de obicei cu o ofertă. Află care e.")
                .Do("rel:ioana:+5").End());

            // ============================================================ Chapter 5: The Block Meeting
            Add(new DialogueBuilder("ch5_viorica_call", true)
                .Line("viorica", "Good evening. Block meeting today at 19:00, in front of entrance B. Attendance compulsory. Mr Albu from Albu Imobiliare is coming with \"a proposal for the owners\".",
                                 "Bună seara. Ședință de bloc azi la ora 19:00, în fața scării B. Prezența obligatorie. Vine domnul Albu de la Albu Imobiliare cu „o propunere pentru proprietari”.")
                .Line("player", "I'll be there.", "Vin.")
                .Line("viorica", "Bring a chair. Last time Domnul Fănel took the only bench and we argued for an hour about that alone.",
                                 "Adu un scaun. Data trecută domnul Fănel a luat singura bancă și ne-am certat o oră doar pe asta.").End());

            Add(new DialogueBuilder("ch5_meeting")
                .Line("narrator", "Twenty neighbours, three dogs, and a man in a suit that costs more than the lift.", "Douăzeci de vecini, trei câini și un domn la costum, care costă mai mult decât liftul.")
                .Line("albu", "Dear owners! Albu Imobiliare brings modern living to Răcădău: a ten-storey residence, underground parking and — for every owner here — two thousand euros for the inconvenience.",
                              "Stimați proprietari! Albu Imobiliare aduce modernitatea în Răcădău: o rezidență cu zece etaje, parcare subterană și — pentru fiecare proprietar de aici — două mii de euro pentru disconfort.")
                .Line("fanel", "Two thousand euros? And parking? Where do I sign?", "Două mii de euro? Și parcare? Unde semnez?")
                .Line("lili", "And where will the children play? In the underground car park?", "Și unde o să se joace copiii? În parcarea subterană?")
                .Line("albu", "There will be a modern playground on the roof terrace. Exclusively for residents.", "Va fi un loc de joacă modern pe terasa blocului. Exclusiv pentru locatari.")
                .Line("viorica", "You've been abroad, you've seen the world. What do you say?", "Tu ai fost prin străinătate, ai văzut lume. Tu ce zici?")
                .Then("args", "narrator", "The neighbours are looking at you.", "Vecinii se uită la tine.")
                .OptIf("!flag:m_kids", "The roof playground is for HIS residents. Our kids get nothing.", "Locul de joacă de pe terasă e pentru locatarii LUI. Copiii noștri nu primesc nimic.", "kids", "set:m_kids")
                .OptIf("!flag:m_permit", "Ecoul Bârsei says the permit was signed in record time. Ask yourselves why.", "Ecoul Bârsei zice că autorizația a fost semnată în timp record. Întrebați-vă de ce.", "permit", "set:m_permit")
                .OptIf("!flag:m_shadow", "Ten floors right in front of our windows. We'll live in the shade, and our flats will lose value.", "Zece etaje chiar în fața geamurilor noastre. O să trăim în umbră, iar apartamentele noastre o să piardă din valoare.", "shadow", "set:m_shadow")
                .OptIf("!flag:m_sold", "We could negotiate for more money.", "Am putea negocia mai mulți bani.", "sold", "set:m_sold")
                .Opt("That's all I have to say.", "Asta e tot ce am de zis.", "vote")
                .Node("kids", "andreea", "Exactly! My daughter is four. Where should she play, in the stairwell?", "Exact! Fata mea are patru ani. Unde să se joace, pe scară?").Goto("args")
                .Node("permit", "albu", "My permits are perfectly legal. I don't know who writes for that paper, but I know very good lawyers.",
                                        "Autorizațiile mele sunt perfect legale. Nu știu cine scrie la ziarul ăla, dar cunosc avocați foarte buni.")
                .Then("permit2", "lili", "When someone mentions lawyers this early, something smells.", "Când cineva pomenește de avocați atât de devreme, ceva miroase.").Goto("args")
                .Node("shadow", "fanel", "Hm. My flat faces the playground... Ten floors, you say?", "Hm. Apartamentul meu dă spre locul de joacă... Zece etaje, zici?").Goto("args")
                .Node("sold", "albu", "Now we're talking. A practical person.", "Acum vorbim. Un om practic.").Goto("args")
                .Node("vote", "viorica", "Let's vote. Who is against the project?", "Să votăm. Cine e împotriva proiectului?").Goto("r1")
                .Node("r1", "narrator", "Hands go up, one after another. Even Domnul Fănel's, after a long look at his windows.",
                                        "Mâinile se ridică, una după alta. Chiar și a domnului Fănel, după o privire lungă spre geamurile lui.")
                    .If("flag:m_kids&flag:m_permit&!flag:m_sold", "r2").Do("set:block_united").Goto("united")
                .Node("r2", "narrator", "Hands go up, one after another. Even Domnul Fănel's, after a long look at his windows.",
                                        "Mâinile se ridică, una după alta. Chiar și a domnului Fănel, după o privire lungă spre geamurile lui.")
                    .If("flag:m_kids&flag:m_shadow&!flag:m_sold", "r3").Do("set:block_united").Goto("united")
                .Node("r3", "narrator", "Hands go up, one after another. Even Domnul Fănel's, after a long look at his windows.",
                                        "Mâinile se ridică, una după alta. Chiar și a domnului Fănel, după o privire lungă spre geamurile lui.")
                    .If("flag:m_permit&flag:m_shadow&!flag:m_sold", "r4").Do("set:block_united").Goto("united")
                .Node("r4", "narrator", "Half the hands go up. The other half stay in pockets, where the two thousand euros would go.",
                                        "Jumătate din mâini se ridică. Cealaltă jumătate rămâne în buzunare, acolo unde ar ajunge cele două mii de euro.")
                    .Do("set:block_divided").Goto("card")
                .Node("united", "albu", "Votes on a pavement don't stop cranes, dear neighbours.", "Voturile de pe trotuar nu opresc macaralele, dragi vecini.").Goto("card")
                .Node("card", "albu", "You. Here is my card. When you get tired of being a hero, call me. I always need smart people.",
                                      "Dumneata. Poftim cartea mea de vizită. Când te saturi să fii erou, sună-mă. Am mereu nevoie de oameni deștepți.")
                .Do("unlock:albu", "rel:albu:-10").End());

            Add(new DialogueBuilder("ch5_costel_after")
                .Line("costel", "I watched from the bench. You spoke well. But Albu doesn't lose — he waits.", "Am văzut de pe bancă. Ai vorbit bine. Dar Albu nu pierde — așteaptă.")
                .Line("player", "Then we need something he can't wait out.", "Atunci ne trebuie ceva ce nu poate aștepta să treacă.")
                .Line("costel", "Go and see Gică at the Garages, near Bartolomeu. He fixed Albu's Mercedes for years. Mechanics hear everything — people talk to their cars, and to their mechanics.",
                                "Du-te la Gică, la Garaje, lângă Bartolomeu. I-a reparat lui Albu Mercedesul ani de zile. Mecanicii aud tot — oamenii vorbesc cu mașinile lor și cu mecanicii lor.")
                .Opt("Gică? From our class? The one who started the headmaster's car with a screwdriver?", "Gică? Din clasa noastră? Ăla care a pornit mașina directorului cu o șurubelniță?", "gica")
                .Opt("I'll go.", "Mă duc.", "go")
                .Node("gica", "costel", "The very same. He's a businessman now. Don't ask what business.", "Chiar el. Acum e om de afaceri. Nu întreba ce afaceri.").Goto("go")
                .Node("go", "costel", "And take him some beer. Gică talks better with a beer.", "Și du-i niște bere. Gică vorbește mai bine cu o bere în mână.")
                .Do("unlock:gica").End());

            // ============================================================ Chapter 6: Gică
            Add(new DialogueBuilder("ch6_gica")
                .Line("gica", "Well, well! Look who remembered the Garages! Come in, mind the oil. Beer?", "Ia te uită! Cine și-a adus aminte de Garaje! Intră, ai grijă la ulei. Bere?")
                .Line("player", "I need to know about Albu.", "Trebuie să aflu despre Albu.")
                .Line("gica", "Albu... Albu pays cash and tips badly. And he talks on the phone while I'm lying under his car.",
                              "Albu... Albu plătește cash și dă bacșiș prost. Și vorbește la telefon cât timp eu stau sub mașina lui.")
                .Line("gica", "Two things I know. One: he gives \"envelopes\" to a clerk at City Hall, Mirel Stan, for his permits. Two: he owes big money to people you don't want to owe money to.",
                              "Două lucruri știu. Unu: îi dă „plicuri” unui funcționar de la Primărie, Mirel Stan, pentru autorizații. Doi: datorează bani mulți unor oameni cărora nu vrei să le datorezi bani.")
                .Then("dark3", "gica", "And three: he keeps everything in a red folder, in the safe in his office. With that folder, a man could have Albu in his pocket. A man... or two old school friends.",
                                       "Și trei: ține totul într-un dosar roșu, în seiful din birou. Cu dosarul ăla, un om l-ar putea avea pe Albu la mână. Un om... sau doi prieteni din școală.").If("dark", "clean3")
                .Goto("choose")
                .Node("clean3", "gica", "Proof, though, I don't have. For that you need the police — or that journalist friend of yours.",
                                        "Dovezi însă n-am. Pentru asta îți trebuie poliția — sau prietena ta jurnalistă.").Goto("choose")
                .Node("choose", "gica", "So? What are you going to do?", "Deci? Ce vrei să faci?")
                .Opt("Thanks, Gică. I'm taking this to the police.", "Mersi, Gică. Duc asta la poliție.", "legit")
                .OptIf("dark", "Tell me more about this red folder.", "Spune-mi mai multe despre dosarul ăsta roșu.", "dark1")
                .Node("legit", "gica", "Agent Pop is a decent guy, for a cop. Ask for him at the Municipal Police. And keep my name out of it.",
                                       "Agentul Pop e om de treabă, pentru un polițist. Întreabă de el la Poliția Municipiului. Și pe mine lasă-mă deoparte.")
                .Do("path:legit", "unlock:pop", "rel:gica:+3").End()
                .Node("dark1", "gica", "Not so fast. First I need to know you're with me. A client ordered a car — a black Audi, parked in Coresi. Bring it to the Garages and we're partners.",
                                       "Nu așa repede. Întâi trebuie să știu că ești cu mine. Un client a comandat o mașină — un Audi negru, parcat în Coresi. Adu-l la Garaje și suntem parteneri.")
                .Opt("I'm in.", "Sunt în joc.", "in", "path:dark", "respect:garaje:+10", "rel:gica:+10")
                .Opt("No. I don't do that.", "Nu. Asta nu fac.", "legit")
                .Node("in", "gica", "That's my old friend. The car's location is on your phone. Don't scratch it.", "Ăsta e prietenul meu de demult. Locația mașinii e pe telefonul tău. Nu-l zgâria.").End());

            Add(new DialogueBuilder("ch6_pop_legit")
                .Line("pop", "Agent principal Pop. I was told you asked for me. Sit down.", "Agent principal Pop. Mi s-a spus că ați întrebat de mine. Luați loc.")
                .Line("player", "It's about Albu Imobiliare. Bribes for permits, through a clerk called Mirel Stan.", "E vorba de Albu Imobiliare. Șpagă pentru autorizații, printr-un funcționar pe nume Mirel Stan.")
                .Line("pop", "Do you know how many times a month someone sits in that chair and says \"bribe\"? Everybody knows. Nobody brings documents.",
                             "Știți de câte ori pe lună se așază cineva pe scaunul ăla și zice „șpagă”? Toată lumea știe. Nimeni nu aduce acte.")
                .Opt("And if I bring documents?", "Și dacă aduc acte?", "docs")
                .Opt("So you won't do anything?", "Deci nu faceți nimic?", "nothing")
                .Node("docs", "pop", "Then I open a file the same day and send it to the anti-corruption prosecutors. That's a promise.",
                                     "Atunci deschid un dosar în aceeași zi și îl trimit la procurorii anticorupție. Asta e o promisiune.").Goto("end")
                .Node("nothing", "pop", "I do what the law allows. Bring me something on paper and the law allows a lot.",
                                        "Fac ce îmi permite legea. Aduceți-mi ceva pe hârtie, și legea îmi permite multe.").Goto("end")
                .Node("end", "pop", "And be careful. People like Albu don't like questions.", "Și aveți grijă. Oamenilor ca Albu nu le plac întrebările.")
                .Do("rel:pop:+10").End());

            Add(new DialogueBuilder("ch6_gica_after", true)
                .Line("gica", "The Audi is in the garage without a scratch. You've still got the touch!", "Audi-ul e în garaj, fără o zgârietură. Încă te pricepi!")
                .Line("gica", "Here's your share. We're partners now. When it's time for the folder, I'll call you.", "Uite partea ta. Acum suntem parteneri. Când vine vremea pentru dosar, te sun.")
                .Do("money:+1500", "respect:garaje:+10").End());

            // ============================================================ Chapter 7: Winter
            Add(new DialogueBuilder("ch7_mama_sick", true)
                .Line("mama", "Hello... don't panic, it's just a cold. Thirty-nine degrees, but just a cold.", "Alo... nu te speria, e doar o răceală. Treizeci și nouă de grade, dar doar o răceală.")
                .Line("player", "Mum! Do you need anything?", "Mamă! Ai nevoie de ceva?")
                .Line("mama", "If you happen to pass a pharmacy... some painkillers. And mountain tea. But only if you're passing! Don't come through all this snow just for me.",
                              "Dacă treci pe lângă o farmacie... niște analgezice. Și ceai de munte. Dar doar dacă treci! Nu veni prin zăpada asta doar pentru mine.")
                .Line("player", "I'm coming, Mum.", "Vin, mamă.").End());

            Add(new DialogueBuilder("ch7_mama_home")
                .Line("mama", "You came through all that snow... come here. Your hands are like ice.", "Ai venit prin toată zăpada asta... vino încoace. Ai mâinile ca gheața.").Do("take:paracetamol", "take:ceai")
                .Line("player", "Painkillers, tea, and lemons. Lie down.", "Analgezice, ceai și lămâi. Întinde-te.")
                .Line("mama", "Your father used to do the same. He'd come home with tea and curse the snow ploughs.", "Și taică-tu făcea la fel. Venea acasă cu ceai și înjura plugurile de zăpadă.")
                .Line("mama", "I heard about the meeting. About Albu. Viorica told me everything — of course.", "Am auzit de ședință. De Albu. Viorica mi-a spus tot — bineînțeles.")
                .Then("warn", "mama", "And people saw Gică's car outside your block. Puiule, I know that boy's mother. Be careful who you call a friend.",
                                      "Și lumea a văzut mașina lui Gică în fața blocului tău. Puiule, o cunosc pe mama băiatului ăstuia. Ai grijă pe cine numești prieten.").If("flag:path_dark", "proud")
                .Goto("gift")
                .Node("proud", "mama", "Your grandmother would be proud. She planted the cherry tree behind the block, did you know?",
                                       "Bunica ta ar fi mândră. Ea a plantat cireșul din spatele blocului, știai?").Goto("gift")
                .Node("gift", "mama", "Take your father's winter jacket from the wardrobe. It's warmer than anything you bought in Spain.",
                                      "Ia geaca de iarnă a lui taică-tu din dulap. E mai călduroasă decât orice ți-ai luat în Spania.")
                .Do("give:geaca", "rel:mama:+10").End());

            Add(new DialogueBuilder("ch7_costel_snow")
                .Line("costel", "Help! Well, not \"help\". But... my Dacia is under a metre of snow, and my back is under seventy-eight years.",
                                "Ajutor! Mă rog, nu „ajutor”. Dar... Dacia mea e sub un metru de zăpadă, iar spatele meu e sub șaptezeci și opt de ani.")
                .Line("player", "Give me the shovel.", "Dă-mi lopata.")
                .Line("costel", "Dig around the wheels first. And don't hit the mirror, it's original — from '89!", "Sapă întâi pe lângă roți. Și nu lovi oglinda, e originală — din '89!")
                .Do("rel:costel:+5").End());

            Add(new DialogueBuilder("ch7_ioana_call", true)
                .Line("ioana", "Are you sitting down? The permit for the playground came out this morning. Signed by Mirel Stan, three days after the application. Normally it takes three months.",
                               "Stai jos? Autorizația pentru locul de joacă a ieșit azi-dimineață. Semnată de Mirel Stan, la trei zile după cerere. În mod normal durează trei luni.")
                .Line("player", "Can we prove it was bought?", "Putem dovedi că a fost cumpărată?")
                .Line("ioana", "The approvals file is in the City Hall archive. Someone who went through it carefully would find what's missing — or what's forged.",
                               "Dosarul de avizare e în arhiva Primăriei. Cineva care l-ar cerceta atent ar găsi ce lipsește — sau ce e falsificat.")
                .Then("hint", "ioana", "And I hear Albu keeps his own records somewhere. People like him always do.",
                                       "Și am auzit că Albu își ține propriile socoteli undeva. Oamenii ca el o fac mereu.").If("flag:path_dark")
                .End());

            // ============================================================ Chapter 8: The Evidence
            Add(new DialogueBuilder("ch8_ioana_legit")
                .Line("ioana", "Show me what you found... Oh. Oh, this is good. The public consultation report is dated AFTER the permit.",
                               "Arată-mi ce-ai găsit... Oh. Oh, asta e bun. Raportul consultării publice e datat DUPĂ autorizație.")
                .Line("ioana", "And look: the playground has been registered as \"unused land\" since last year. Someone changed the land register. Same signature: Mirel Stan.",
                               "Și uite: locul de joacă e trecut ca „teren neutilizat” de anul trecut. Cineva a modificat cartea funciară. Aceeași semnătură: Mirel Stan.")
                .Line("player", "Is it enough?", "E suficient?")
                .Line("ioana", "For an article, yes. For a prosecutor, take it to your police officer. I'll publish the moment he opens a file.",
                               "Pentru un articol, da. Pentru un procuror, du-le polițistului tău. Eu public în clipa în care deschide dosarul.")
                .Do("give:acte_arhiva", "rel:ioana:+10").End());

            Add(new DialogueBuilder("ch8_pop")
                .Line("pop", "You came back. With paper, I see.", "V-ați întors. Cu hârtii, văd.")
                .Line("narrator", "Agent Pop reads every page twice. Then he takes off his glasses.", "Agentul Pop citește fiecare pagină de două ori. Apoi își scoate ochelarii.")
                .Line("pop", "This is a forged land register and a backdated report. This is a file.", "Asta e o carte funciară falsificată și un raport antedatat. Asta e un dosar.")
                .Line("pop", "One more thing, and it stays between us. Albu bought a plane ticket from Ghimbav. One way. For Sunday.",
                             "Încă ceva, și rămâne între noi. Albu și-a cumpărat bilet de avion de la Ghimbav. Doar dus. Pentru duminică.")
                .Line("player", "Sunday is the Junii parade.", "Duminică e parada Junilor.")
                .Line("pop", "Half the police will be in Șchei for the parade. He knows that. Keep your phone on.",
                             "Jumătate din poliție o să fie în Șchei pentru paradă. El știe asta. Țineți telefonul deschis.")
                .Do("take:acte_arhiva", "rel:pop:+10").End());

            Add(new DialogueBuilder("ch8_gica_call", true)
                .Line("gica", "Tonight. Two o'clock. Albu's office in Centrul Nou. The guard sleeps like a baby between one and four.",
                              "La noapte. La ora două. Biroul lui Albu din Centrul Nou. Paznicul doarme ca un prunc între unu și patru.")
                .Line("gica", "You open the safe — you've got the hands for it. I keep watch. I'll leave you a lock pick at the Garages.",
                              "Tu deschizi seiful — ai mâini bune. Eu stau de șase. Îți las un șperaclu la Garaje.")
                .Do("give:sperla").End());

            Add(new DialogueBuilder("ch8_gica_folder")
                .Line("gica", "Is that it? The red folder? Give it here... Look at this! Payments, dates, names. Mirel Stan. Half of City Hall. And the Ravens — Albu owes them a fortune.",
                              "Ăsta e? Dosarul roșu? Dă-l încoace... Uite! Plăți, date, nume. Mirel Stan. Jumătate din Primărie. Și Corbii — Albu le datorează o avere.").Do("take:dosar_rosu")
                .Line("gica", "With this, Albu works for us now. His company, his projects... we're property developers, brother!",
                              "Cu ăsta, Albu lucrează de acum pentru noi. Firma lui, proiectele lui... suntem dezvoltatori imobiliari, frate!")
                .Opt("And the playground?", "Și locul de joacă?", "swings")
                .Opt("This is going too far, Gică.", "Asta merge prea departe, Gică.", "far")
                .Node("swings", "gica", "If you want your swings, you'll get your swings. Small price.", "Dacă vrei leagănele tale, ai leagănele tale. Preț mic.").Do("set:playground_deal").Goto("copy")
                .Node("far", "gica", "Too far is where the money is.", "Prea departe e acolo unde sunt banii.").Goto("copy")
                .Node("copy", "narrator", "While Gică counts the pages, you could photograph a few with your phone.", "Cât timp Gică numără paginile, ai putea fotografia câteva cu telefonul.")
                .Opt("Take photos for Ioana, quietly.", "Faci poze pentru Ioana, pe ascuns.", "photo", "set:copy_to_ioana")
                .Opt("Leave it.", "Lași așa.", null)
                .Node("photo", "narrator", "Click. Click. Gică doesn't notice.", "Clic. Clic. Gică nu observă.").End());

            Add(new DialogueBuilder("ch8_albu_threat", true)
                .Line("albu", "Good evening. You know who this is. I'll be brief — I'm a busy man.", "Bună seara. Știți cine sunt. O să fiu scurt — sunt un om ocupat.")
                .Line("albu", "Some people are asking questions about my business. Questions are like snow in Brașov: they melt, or they cause accidents.",
                              "Unii oameni pun întrebări despre afacerile mele. Întrebările sunt ca zăpada la Brașov: se topesc, sau provoacă accidente.")
                .Opt("Is that a threat?", "E o amenințare?", "threat")
                .Opt("The playground stays.", "Locul de joacă rămâne.", "stays")
                .Node("threat", "albu", "It's a weather forecast.", "E o prognoză meteo.").Goto("end")
                .Node("stays", "albu", "We'll see who stays.", "Vom vedea cine rămâne.").Goto("end")
                .Node("end", "narrator", "He hangs up.", "A închis.").End());

            // ============================================================ Chapter 9: The Junii of Brașov
            Add(new DialogueBuilder("ch9_costel_junii")
                .Line("costel", "Don't laugh! The costume still fits. Almost.", "Nu râde! Costumul încă îmi vine. Aproape.")
                .Line("player", "Nea Costel, you ride with the Junii?", "Nea Costel, sunteți jun?")
                .Line("costel", "With the Junii Bătrâni, since 1972. My grandfather rode, my father rode, and I ride. The horse is new — the old one retired before I did.",
                                "Cu Junii Bătrâni, din 1972. A călărit bunicul, a călărit tata, călăresc și eu. Calul e nou — cel vechi s-a pensionat înaintea mea.")
                .Line("costel", "Today the whole city comes to Șchei. Even the ones who build towers on our playgrounds. Keep your eyes open.",
                                "Azi tot orașul vine în Șchei. Chiar și cei care construiesc turnuri pe locurile noastre de joacă. Ține ochii deschiși.")
                .Do("rel:costel:+5").End());

            Add(new DialogueBuilder("ch9_pop_call", true)
                .Line("pop", "Pop here. Albu has just left his villa. White Mercedes, heading west on the airport road. My cars are stuck behind the parade.",
                             "Pop la telefon. Albu tocmai a plecat de la vilă. Mercedes alb, spre vest, pe drumul aeroportului. Mașinile mele sunt blocate în spatele paradei.")
                .Line("player", "I'm on my way.", "Sunt pe drum.")
                .Line("pop", "Don't do anything stupid. Just don't let him reach the gate before I do.", "Nu faceți prostii. Doar nu-l lăsați să ajungă la poartă înaintea mea.").End());

            Add(new DialogueBuilder("ch9_pop_arrest")
                .Line("narrator", "At the check-in desk, Domnul Albu is arguing about a suitcase that is far too heavy.", "La ghișeul de check-in, domnul Albu se ceartă pentru o valiză mult prea grea.")
                .Line("pop", "Domnule Albu. Agent principal Pop. You'll have to postpone your holiday.", "Domnule Albu. Agent principal Pop. Va trebui să vă amânați vacanța.")
                .Line("albu", "Do you know who I am? I have friends at City Hall!", "Știți cine sunt eu? Am prieteni la Primărie!")
                .Line("pop", "We know. They're being questioned too.", "Știm. Și ei sunt audiați.")
                .Line("pop", "Thank you. Now go — you'll miss the Junii at Solomon's Rocks.", "Vă mulțumesc. Acum mergeți — o să pierdeți Junii la Pietrele lui Solomon.")
                .Do("rel:pop:+20", "set:albu_arrested").End());

            Add(new DialogueBuilder("ch9_gica_call", true)
                .Line("gica", "Trouble. Albu is running for the airport with a suitcase of money — OUR money. And the Ravens are after him too.",
                              "Belea. Albu fuge la aeroport cu o valiză de bani — banii NOȘTRI. Și Corbii sunt după el.")
                .Line("gica", "Get him before the Ravens do. Bring him to the Garages. In one piece, with the suitcase closed.",
                              "Prinde-l înaintea Corbilor. Adu-l la Garaje. Întreg, și cu valiza închisă.").End());

            Add(new DialogueBuilder("ch9_gica_end")
                .Line("narrator", "Albu sits on an oil drum, his suit grey with dust.", "Albu stă pe un butoi de ulei, cu costumul gri de praf.")
                .Line("gica", "Domnule Albu, meet your new business partners. You'll sign a few papers, and then you can go on that holiday. A long one.",
                              "Domnule Albu, faceți cunoștință cu noii dumneavoastră parteneri. Semnați câteva hârtii și apoi puteți pleca în vacanța aia. Una lungă.")
                .Line("albu", "You're making a mistake. The Ravens will—", "Faceți o greșeală. Corbii o să—")
                .Line("gica", "The Ravens will get their money. From us. With interest.", "Corbii își vor primi banii. De la noi. Cu dobândă.")
                .Line("gica", "Take this, it's your share. Now go and watch the Junii — today you're somebody in this city.",
                              "Ia asta, e partea ta. Acum du-te și vezi Junii — azi ești cineva în orașul ăsta.")
                .Do("money:+8000", "respect:garaje:+25", "set:albu_gone").End());

            Add(new DialogueBuilder("ch9_finale")
                .Line("narrator", "Solomon's Rocks. Horses, brass bands, smoke from a hundred grills. The whole city is here.", "Pietrele lui Solomon. Cai, fanfare, fum de la o sută de grătare. Tot orașul e aici.")
                .Line("mama", "There you are! I saved you a plate. Sit, sit.", "Aici erai! Ți-am păstrat o farfurie. Stai jos, stai jos.")
                .Then("legit", "mama", "Ioana's article is on everybody's phone: \"The playground that beat the developer.\" Nea Costel shows it to everyone, horse included.",
                                       "Articolul Ioanei e pe telefonul tuturor: „Locul de joacă ce l-a învins pe dezvoltator.” Nea Costel îl arată tuturor, inclusiv calului.")
                    .If("flag:albu_arrested", "dark").Goto("united")
                .Node("dark", "mama", "People say Albu has disappeared. And that Gică's boys have new cars and a new office. I don't ask. A mother knows when not to ask.",
                                      "Lumea zice că Albu a dispărut. Și că băieții lui Gică au mașini noi și un birou nou. Eu nu întreb. O mamă știe când să nu întrebe.")
                    .Goto("deal")
                .Node("united", "mama", "And Viorica says the block will plant a new cherry tree on the playground. Where your grandmother's used to be.",
                                        "Și Viorica zice că blocul o să planteze un cireș nou pe locul de joacă. Acolo unde era cel al bunicii.")
                    .If("flag:block_united", "divided").Goto("end")
                .Node("divided", "mama", "The neighbours are still arguing about the playground, of course. But at least it's still there.",
                                         "Vecinii încă se ceartă pentru locul de joacă, bineînțeles. Dar măcar e tot acolo.").Goto("end")
                .Node("deal", "mama", "And the fence behind your block disappeared overnight. Funny, isn't it?", "Și gardul din spatele blocului tău a dispărut peste noapte. Ciudat, nu?")
                    .If("flag:playground_deal", "fence").Goto("leak")
                .Node("fence", "mama", "But the fence behind your block is still there. The cranes are just waiting.", "Dar gardul din spatele blocului e tot acolo. Macaralele doar așteaptă.").Goto("leak")
                .Node("leak", "mama", "Oh, and Ioana's paper printed photos from some red folder. That clerk from City Hall, Mirel Stan, was taken away this morning. They say Gică was furious.",
                                      "A, și ziarul Ioanei a publicat poze dintr-un dosar roșu. Funcționarul ăla de la Primărie, Mirel Stan, a fost ridicat azi-dimineață. Zice lumea că Gică era turbat.")
                    .If("flag:copy_to_ioana", "end").Goto("end")
                .Node("end", "mama", "Brașov keeps changing. New blocks, new people. But some things stay — Tâmpa, the Junii, and you, back home.",
                                     "Brașovul se schimbă mereu. Blocuri noi, oameni noi. Dar unele lucruri rămân — Tâmpa, Junii și tu, acasă.")
                .Then("credits", "narrator", "THE END — but the city keeps going. New buildings appear every time you come back.",
                                             "SFÂRȘIT — dar orașul merge mai departe. Clădiri noi apar de fiecare dată când revii.")
                .Do("rel:mama:+10", "set:story_complete").End());

            return d;
        }
    }
}
