using System;
using System.Collections.Generic;
using System.Text;

namespace NvsHunting
{
    // 2.13: leitor próprio das coordenadas embaixo do minimapa ("44.3, 31.5"), sem OCR do Windows.
    // Bug de 07–08/12: "não está conseguindo ler onde está, várias vezes" (o farol do addon não aparece no jogo dele e o
    // OCR do Windows falha nesse texto pequeno). Amostras: 15 prints do usuário (1920x1080), 90 dígitos 0–9 recortados e
    // rotulados à mão; teste deixando um print de fora de cada vez: 90/90 certos. Cada dígito = 6 x 10 px do canal mínimo
    // (alinhado pela borda esquerda e pela base), normalizado 0..1; vizinho mais próximo. Só para tela de 1080 de altura.
    static class CoordReader
    {
        const string Data =
            "40606060606060606063b1806060671ff5e050619ca935a0306a63b925c032aca01946e2883cac9eedb27060200b77f0006060606010206060606060" +
            "640606060606060606063b1806060671ff5e050618ca935a0306a63b925c032aca01946e2883cac9eedb27050200b77f000606060601020606060606" +
            "06308080808080808395a390808087b6ade59080808048a78050839cede250408080645ee0708080829ff0139bdadde5a00081713030105080807070" +
            "808315174753320b0a5c9366140642a988e059087854178b77056a5fcfde2504521e0545ee0711080729ff0139bdadde5a0008171303010508080808" +
            "0808107070707070707073907070721ffb406070707b4af01070707b4b101070707b4b101070707b4b101070707fffc0107820707000007070707070" +
            "707075080808080808083a4a4a290808ee8b8b6a0708ee0104040508debbde5b0808080124ff0608080819ff0019ad9cce5a00080814030206080808" +
            "08080841818191918181818194a281818187bff66161828cd96580e18ab48915f0e38cd079971308bccc8eeda2f180a02b57e0017171817040a17171" +
            "717171721b1b1b1b1b1b1b4867491b1b1b9573df731b1b1b0d9f79111b1b3af01b0f1b1bd156021a1885a405141b46ffcfbee12a1b16000507041b1b" +
            "1b1b1b1b91919171717171a1a2a716019192bed70a1da19a782000eea1995c50c19ca1919b3c360ff19191a06b17e191960b9600604192a100610171" +
            "91916191951a1a1a1a1a1a1b495858391b1bf0929172171bf0020d0d101be0bbe0671b1b1b0428ff121c1c1c2aff002bb3a4d166001a19190b05121a" +
            "1b1b191b1b21b1b1b1b1b1b1b4967491b1b1b9573df731c1b1b0d9f79101b1b3af01b0e1b1bd15502191b85a405141b48ffcfbee02a1b16000507041" +
            "b1b1c1b1b1a71b1b1c1c1b1c1b4c5c5c5c1b2cae79aafe131b1a0a9784001b1b1bff1d0d1b1b7cbe00191b1bee42071b1b5cff02141b1b1b13001b1b" +
            "1b1b1b1b1b1b6171717171717171717172a3e17172bd99e281717ff501406188cc67ad6ec18b2830309e5178bd20916d91716d4d1c4b117171614000" +
            "31717161614176171717171717171717172a3d12172ad99e281416ff4f1408188cc67ad6ec52b2830309e53d86d20a18d90011d4d1c6b20417171400" +
            "031717161714179181a181817171a1b2c72611a1a2bee71a2da1aa882000fea1a95c50d1acb1a1bb3c461ff1a1c1c07b17f1a1b62b96107051b2b110" +
            "7111a1a1a171a1a6161616161616171818172b3d17182bd99e291818ff501606188cc67ad6ec18b283030ae5178bd20a18d91717d4d1c6b218171614" +
            "000317171716141751b1b1b1b1c1c1b4958583a1c1cf0929172181cf0020d0d101be0bbe0671b1b1b0428ff12141b1b2aff0025b3a4d166001c1a1a0" +
            "b05121c1c1c1a1b1b12a48669943100c2b7b8b3a0a30f9c46622101cb8a9040c191bbbb1091f1e1bbbb1091c1c1bbab1091b1b1bfff9091b1b1b1b00" +
            "001c1b1b1b1b1c1b1b613131313131313131313263a131326d89c251313ff4c14051389c37bd5eb13b0810108e61389d30813d81313d4d1c3b013131" +
            "314000113131313121301414141414141414146958141014df8abaaa1379ac0009ff14ac730414bd4a9b820a14bd3864ca0814f0030ebadbdf790714" +
            "14150000141414141314447101f674c354b445f7842113a77a3ff640a2e74d796580a12c44b905d0c2ecb02966f2d88cac7edd92c130801b47d00131" +
            "313150309131315131513516161617171717465555361717ef9190701417ef020b0b0e17e0bbe0651717170327ff1017171827ff0027b2a2d1630017" +
            "161809050f171717161717819191919191919192a6b5b19153ae05a77de0f6cce0512ef1919bbfff06b115bbf1a6eff00ae780913aa003add989cce1" +
            "01915161c091919191916182141617171717174564461718179371df711717180b9f790e181836ef1a0d1817d15302161783a205111846ffcebee027" +
            "17130005060318181818181841818181818181717184a281817177bff66161827cd96580d17ab48915f0e38cd059971308bccc8eeda2e170a02b57e0" +
            "016161717030a17161717161721b1b1b1b1b1b1b4867481b1b1b9573df731b1a1b0d9f79101b1a39f01b0e1b1bd15502191785a305141b45ffcfbee0" +
            "2a1b16000507031b1b1b1b191891a18181815181a182a715f16182aee70a2da18a782000eea1a95c50d18cb1a1ab3c45fff181a1a07b07f181861b95" +
            "f0605182b10071018171817181a51a1a1a1b1c1c1b4958583a1c1bf0929172171af0020c0c101ae0bbe0671a1a1a0328ff121a1a1a2aff002ab3a3d1" +
            "66001b19190b05121b1b1b191b1b21c1c1b1b1b1b1c4967491b1b1b9573df741c1b1b0da079111b1b39f01b0e1b1bd15502191b85a405141b49ffcfb" +
            "ee02a1b16000507041b1b1b1b1b1b71c1c1b1b1b1b1c4c5c5c5c1b2cae79aafe121c1a0a9784001c1c1bff1d0d1b1c7dbe00191a1cef42071b1a5cff" +
            "02141b1a1a13001b1b1a1a1b1b1a1b52c2c2c2c2c2c2d566464482c24f19796782326f10313131829e2bce2712c2829062cff1d29282a39ff0037b8a" +
            "ad46f0028251e11081c2a2a2a272a2a82f2f2e2f2d2c2f2f3e776b2c2545e1627bdf1a74d0071bef2f2dbffff1751f6bc5216ffe00b581102daf004d" +
            "dd9ea8d41e2d251a25152d2c2c2d29276272828272725242528293a4c1b1f35dca7371b18ff54130c188ac578d6ea1fb2810008e42994d20e20d82a2" +
            "ad6d1cbb70329291703062829292a2529324232323242426506d5025261f8876e069271f2012917919214bd2e12f122c281c49ee1e2c2d2c47ff0357" +
            "c7b9e36f002c321c0f061d2c2c29292c2c62b2e2b2d2f2e2e2d303043542f3143ddab421e30ff64251d1695ca81daed24b88c121ce60499d41d30dc0" +
            "035d7d1cbba233534251114353534342f34421202322222521212123503227252381ff69272634d098542525b15190622243d0089c722190cec6efda" +
            "21210c00b57b0323222122032322232223224826e736a55517074705f7054666a619cff7a545967db9d4b4255c5698f623c60dc0ea8763d9ad4c5f2d" +
            "b3a421500b4765a4d596061087f6e61626060858736b7a7a76576f7ba297744281f08b90e8259fe0003ff22960c9fff79a4890d61e64fe49c5970f49" +
            "b4006fe0acb2da277260182e19656973846d43360482a253549676e7c592b3a67a18be375326a4e2ea47d258580deed4f2280664c55ef47786e6a8af" +
            "f0586dbd0eb8700515e2a210a2656686452463851e223632312b1f526a6a4e2b22f19598791835f00217151043e1bce5802d49270430ff223e292850" +
            "ff0045baacd87900392a2112082631393921243b02e2d31303d3a2e2c337b753e1a20e39ec4b6117fb80c20ff30b480152ac524a48a1f31c40074cc1" +
            "333f4002fbbdce595293a2d200d0e3f3e2f343543427302c292014282c2c244b222e28237fff5f2d2831cf95532528b14b8f5c2048d203996f2495d0" +
            "c7efdb24290800b47b02161726290026131626271a40b0b0b0b0c0b0b0b0b3f1d0c0b0b74ff600a0b1cca935a050ba73e915d052dca02946e2985cac" +
            "8eeda290b0400b67e000a0a0b0b01040a0a0a0b0b0b40b0c0b0b0a0b0b0a093f1c0b0a0a73ff600a0a1cca935a060ba73e915d052dca02956e2984ca" +
            "c8eeda290a0401b67e000b0b0b0b02040b0b0b0c0c0c70e0e0d0d0c0c0e405151510c1da873a7ff0a0c0c049582000d0e0eff18060d0e75ba000d0d0" +
            "eee3d040e0d52ff010b0d0c0c0a000d0d0c0c0d0d0d0d30d0d0d0e0e0e0d3e5e3e0e0d0d7e6cde5b0d0d0d078c78090d3ecfdf28070d0d0a46ee0b0e" +
            "0e0d2dff013ebfaedf5c000c1b140402090c0d0c0c0e0e10d0d0d0d0d0d0d0a3d0d0d0d25feb6090c0c0db6ae040c0d0db6b0040f100db6b1060f0f0" +
            "fb7b1040d0c0ffffb040d850d0d00000d0d0d0d0d0d0d0d90a0a0a0a0a0a0a0a1e68560a0a1eeb679fd90ca17b0007ea0d8fc4060dc70d0db1c357ff" +
            "0a0c0c02b07a0a0c56b45702010c1e0802070c0c0c0a0c0c51c1a1a1a1c1e194957583d1e1cf09293731a1af0020f0e111ce1bce167191d1d0428ff1" +
            "11c1b1a29ff002bb3a3d165001c1a190b05121b1c1b191b1c6252325212122252321223247202233d9a2341520ff551f141f90c781d9ed15b5891016" +
            "e80090d41520da0022d6d3c8b5162222200b0d22222223212381b1a19191a1a1d1b2b6c5c1b1a3ce05c78df196dcf0014ef1b1abcfff16c1a5dbf166" +
            "bff1aae770316a91839dc979dcf04191412180819191818161661c1819181c1b1c1919192e4313172fd9a02b1616ff541708198cc57ad5eb1bb38303" +
            "0ae6198ad1091cd91918d3d0c6b3191816140003191717161418417191b1c1917181b1c4c2a181a1b7dff661f1a2dce96571419ad4a92621439ce089" +
            "b743387cdc7efdb32140b02b67d001c1d1b1a050e1f1b1b1b1d1f6201c1d242420201b1b25384417162edca5331717ff55170d1290c778d6ec16b584" +
            "0109e4218ed10c1bdb231bd2d0c7b7011c1c130005211c1d181a25618242525252625262526384a252537daa4352525ff58150c2592c877d6ec25b68" +
            "4040fe32492d10e25da2424d2cec8b624242415000424242424202452b2c2b2c2c2b2c566464482c2bf1989779252bf10314141a2be3bce3722b2b2b" +
            "062cff1d1f2a2a39ff0031b8aad46f002a271e11081c2a2a2a272a2a12a2a2a2a2a282d2d572d2d2d40ffc0242b2b2bbda90d2b2b2bc0af0d2b2b2bc" +
            "0af0d2b2b2bc0af0d2b2b2bfff60d2b7f2a2a00002b552a2a2a2a2a2b72a2a2a2a2a2b2c596868682c3bb381affe1f2b280f9b86002b2b2bff23152b" +
            "2b86c200282b2bf04a0c2b2b67ff03212b2a2b1e002a2b2a2b2b2b2b2b92e2e2e2f2f2f2f2f3f7e6e2f213fef7ca7db00ae8c071ee9179ec61a2ece2" +
            "a2eb5c46eff2e2e2e10b2862e2e6dbe6e102e2e3d2010202e2e2e2a2e2e32c2c2c2c2c2c2c5672562c2c2c8e7be16c2c2c2c17947a1d2b56d5e33317" +
            "2b2b234aee262b2b2b47ff0355c6b8e36e002b311c0e061c2b2b28282b2b60e0e0e0e0e0e0e0e0e0e22360e0e22d79a210e0eff4915051088c57dd7e" +
            "c12b1830409e80d86d3060dd70e0ed4d3c2af10101015000117151514121360e0f0f0e0e0e0f0f0f0e22360b0e22d79b210d0eff4915051788c47dd5" +
            "eb55b2830306e73f87d40913d80109d5d3c5b1040e0d150001101210100e0f510101010101010405050301010ef8e8e6d0e10ef0108080a10dfbbdf6" +
            "01010100226ff0b11101020ff0020af9fcf5f00100f1606030b0f0f100f1010311101010101011406040101010806ede5e101110098c780b1240cfdf" +
            "290912100d46ee0e10101030ff0140bfafdf5e00101d1505020b10100f0f100e310101010101010406040100d10806ede5d131010098c780c1040cfd" +
            "f2a0710100d46ee0710110c2cff0140bfaedf5c000d1b140402100d0c0d1318160150b0908090a0f0906624f0b080adc84b8a60873a90005ff09a771" +
            "0617bc0d98840c18bd116bcb0c15ef1717bbdbde7609120e1500000e0a0a080e0b415161716161216161648251415157bff65121525cd96580c16ab4" +
            "7915f0c37cd0598712f8accc8eeda2e160902b57e00151615150309151615141414416151616151616161648251615157aff65141526cc96580c15ab" +
            "45915f0c36cc0598712f88cbc8eeda2e110801b57e0015151515030915151515161641819191819181819194a271617177aff66151627cd96580d16a" +
            "b47915f0e36cd079971308accc8eeda2f160a02b57e001717171603091615151515153181b1c1a1a18194a68491b18198573df6217191b0e8f791019" +
            "48d1e02c0c19191448ee14191b1b37ff0247c2b3e063001924170803101a19171719181191b1b1b16151919491b181830ffbb13191819b8ae0919191" +
            "8bbb20a191819bbb209191819bbb109181918fff907168d19190000181c191916161b1e7181a1b1c1c1c194b5c5c5d1b2bae79aafe111b1a0a988300" +
            "1b1b1dff1b0c1c1b7dbd00151e1dee4006191d5eff01121c1d1a11001a1e1b1818191c1c510101010101010405050301010ef8e8e6d0e10ef0108080" +
            "a10dfbbdf601110100226ff0b10101020ff0020af9fcf5f00100f1607030b1010100f1111110101012121212104012121228ffb80d121212b7af0612" +
            "1212b8b206121212b8b206121212b8b206121312fffc06128a12120001131312121012121380f0f0f0f0f100f0f216555100f32de5474dd0f65cc000" +
            "bef0f0fb9ffef660f54bb156cff0faa74020fa80f32db959acd02100d131705101010100f0e310101011110f11406041111011806edf5f121011098d" +
            "780c1140cfdf290911110d46ee0e11101132ff0140bfb0df6000111d1506020b11101011121281013131313131113246857131336de5575de0d67ce0" +
            "40dee0a12bdffef680f59c11c6eff01ac7a0c14a70036dd999ccd0c140f161c09131212121112712120d141a1e104252575c1e23aa74a8ff13121106" +
            "968200121212ff1a07121278bb00111212ee3f05121256ff010e1212120d00121212121212121250f0e0e0e0e0e0f3e4e4e2e0d0eef8d8d6c070eef0" +
            "10706080edfbbdf5e0d0e0e0225ff090e0e0e1eff001eaf9fcf5d000e0d150503090e0e0e0d0d0d80f0f0f0e0f0f0e0f2065540e0731de5272dc0964" +
            "cc020aee0e0eb9ffef650a54ba166eff00a974040ca70031dc9698cd0a0f0d1419060e0e0e0f0e0e40b0b0c0c0c0c0b0b0c401d0c0b0c74ff600b0c1" +
            "dcb945a060ca93f925d082ecb03956f2a85cac8eeda2a0b0401b67e000c0c0c0c02050c0c0c0c0d0d30f0e0d0d0d0d0f3f5e3e0d0d0e7f6dde5c0e0e" +
            "0e078c78090e3ecfdf28070e0e0b46ee0c0e0e0e2eff013ebfafdf5d000e1b140502090e0e0d0d0e0e30e0e0e0e0f0f0d3c5e3e0e0f0e7e6cde5d0e0" +
            "e0d078c78090e3ecfdf27070e0e0b46ee0c0d0d0d2eff013ebfaedf5d000e1b140402090e0d0d0d0e0e20f0f0f0f0f0f0f3f5f3f0f0f0f8f6dde6e10" +
            "0f0f079d78090f0f30ef17080f0fcf4e010f0f7f9f030c103fffcebddf200f0c000304020f0f101010104212121212122212121523122212080ff6e1" +
            "e2031d09a590f1dae5093600a3dd00b99702890cec8edda29210f02b57e00201e0f0c02051f1c110f0a0d023242524242123222171631e1e0fde8bbc" +
            "a90f76a70108ff0aa9710511bb289882080ebb2962ca050eef000cbadbdd76050c0e1500000d0d0e0e0d0e610140e0d0d0d0b0a0d0d21360d0d22d79" +
            "a210e0fff4915040e87c27dd5eb0faf820306e71087d4060ed70f0ed4d3c2ae000d0d1500010b0d0d0d0b0d60b0b0b0b0b0b0b0b0b0b20340b0b20d6" +
            "9b200d0dff4814040d86c37cd6eb0faf810106e80e88d4060fd80f0ed4d3c3af0e0d0e1400010d0d0d0e0d0d00d0d0d0e0e0f0d0e0f6655110c0fdd8" +
            "9baa80e77aa0108ff10aa730411bc4b9a82090fbb3863ca070eef030cbadbdd75050e0e1500000e0e0d0d0c0d511100f0f0f0f103f4f4f2f100fef8d" +
            "8d6d0e0fef0108080b10dfbbdf60120f100226ff0b0f101020ff001faf9fcf5e000e0d1506030a0f0f0f0e0f0f";

        public static DateTime LastOk = DateTime.MinValue;
        static List<KeyValuePair<char, double[]>> samples;
        static List<KeyValuePair<char, double[]>> Samples
        {
            get
            {
                if (samples != null) return samples;
                var l = new List<KeyValuePair<char, double[]>>();
                const int n = 60;
                for (int i = 0; i + 1 + 2 * n <= Data.Length; i += 1 + 2 * n)
                {
                    var v = new double[n];
                    for (int k = 0; k < n; k++) v[k] = Convert.ToInt32(Data.Substring(i + 1 + 2 * k, 2), 16) / 255.0;
                    l.Add(new KeyValuePair<char, double[]>(Data[i], v));
                }
                samples = l;
                return l;
            }
        }

        // Faixa do texto em pixels de 1080 (âncora à direita): x 1760–1860, y 212–232.
        public static MapPos? Read(Frame f)
        {
            if (f == null || Math.Abs(f.H - 1080) > 3) return null;
            int X0 = f.W - (1920 - 1760), Y0 = 212, W = 100, H = 20;
            if (X0 < 0) return null;
            var mn = new int[H, W];
            var ink = new bool[H, W];
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    int c = f.Get(X0 + x, Y0 + y), r = Frame.R(c), g = Frame.G(c), b = Frame.B(c);
                    int lo = Math.Min(r, Math.Min(g, b)), hi = Math.Max(r, Math.Max(g, b));
                    mn[y, x] = lo; ink[y, x] = lo > 140 && hi - lo < 45;
                }
            // colunas com tinta → letras
            var runs = new List<int[]>();   // s, e, r0, r1
            for (int x = 0; x < W; )
            {
                bool any = false; for (int y = 0; y < H; y++) if (ink[y, x]) { any = true; break; }
                if (!any) { x++; continue; }
                int s = x;
                while (x < W) { bool a2 = false; for (int y = 0; y < H; y++) if (ink[y, x]) { a2 = true; break; } if (!a2) break; x++; }
                int r0 = H, r1 = -1;
                for (int y = 0; y < H; y++) for (int xx = s; xx < x; xx++) if (ink[y, xx]) { r0 = Math.Min(r0, y); r1 = Math.Max(r1, y); }
                runs.Add(new[] { s, x, r0, r1 });
            }
            if (runs.Count < 5 || runs.Count > 12) return null;
            int bottom = -1;
            foreach (var r in runs) if (!(r[3] - r[2] + 1 <= 2 && r[1] - r[0] <= 2)) bottom = Math.Max(bottom, r[3]);
            if (bottom < 7 || bottom + 2 >= H) return null;
            // 4.72 (Regra 101): tom do chão atrás do texto (metade dos pontos da faixa é mais escura que ele); ver embaixo
            var tones = new int[256]; int ground = 0;
            for (int y = 6; y < H; y++) for (int x = 0; x < W; x++) tones[mn[y, x]]++;
            for (int sum = tones[0]; sum < W * (H - 6) / 2 && ground < 255; ) sum += tones[++ground];
            var sb = new StringBuilder(); int end = -1, dots = 0; bool comma = false;
            foreach (var r in runs)
            {
                // 4.72 (Regra 101): número que se apagou em cima da grama deixa um buraco ("41.4" virava "4.4"): melhor não ler do que ler errado.
                // Medido em 1.689 leituras: 1 a 3 pixels entre um e outro, 4 ou 5 só depois da vírgula.
                if (end >= 0 && r[0] - end > (comma ? 6 : 3)) return null;
                bool dot = r[3] - r[2] + 1 <= 2 && r[1] - r[0] <= 2; end = r[1]; comma = dot && ++dots == 2;
                if (dot) { sb.Append('.'); continue; }
                if (r[1] - r[0] > 7 || r[0] < 1 || r[0] + 5 > W) return null;
                double best = double.MaxValue, second = double.MaxValue; char bc = '?';
                var bestBy = new Dictionary<char, double>();
                // 4.72 (Regra 101; 22/12, Selva Maleva): a beirada esquerda da letra é meio transparente e, em cima de chão escuro, não conta como tinta: o dígito
                // ficava 1 pixel fora do lugar e TODO 6 era lido como 5 ("46.2" = "45.2"). E na areia clara de dia a sombra preta da letra deixava o chão tão claro
                // quanto o meio dela ("42.1, 48.7" não era lido). Compara com 1 pixel para cada lado, com e sem a sombra (tudo mais escuro que o chão = chão):
                // 2.609 dígitos certos em 2.609 nas fotos dele (2.605 contra a posição do addon, 4 a olho). Só vale sem o addon: com ele a posição vem do farol.
                for (int pass = 0; pass < 6; pass++)
                {
                    int left = r[0] - 2 + pass % 3, floor = pass < 3 ? 0 : ground; if (left < 0 || left + 6 > W) continue;
                    var v = new double[60]; int k = 0; double vmin = 999, vmax = -1;
                    for (int y = bottom - 7; y <= bottom + 2; y++)
                        for (int x = left; x < left + 6; x++) { double val = Math.Max(mn[y, x], floor); v[k++] = val; vmin = Math.Min(vmin, val); vmax = Math.Max(vmax, val); }
                    for (int i = 0; i < 60; i++) v[i] = (v[i] - vmin) / (vmax - vmin + 1e-6);
                    foreach (var smp in Samples)
                    {
                        double d = 0; var t = smp.Value;
                        for (int i = 0; i < 60; i++) { double q = v[i] - t[i]; d += q * q; }
                        double old; if (!bestBy.TryGetValue(smp.Key, out old) || d < old) bestBy[smp.Key] = d;
                    }
                }
                foreach (var kv in bestBy)
                {
                    if (kv.Value < best) { second = best; best = kv.Value; bc = kv.Key; }
                    else if (kv.Value < second) second = kv.Value;
                }
                if (best > 4.0 || best > second * 0.7) return null;   // não parece nenhum dígito com certeza
                sb.Append(bc);
            }
            // "dd.d.dd.d" (a vírgula também vira ponto)
            var m = System.Text.RegularExpressions.Regex.Match(sb.ToString(), @"^(\d{1,3})\.(\d)\.(\d{1,3})\.(\d)$");
            if (!m.Success) return null;
            double px = int.Parse(m.Groups[1].Value) + int.Parse(m.Groups[2].Value) / 10.0;
            double py = int.Parse(m.Groups[3].Value) + int.Parse(m.Groups[4].Value) / 10.0;
            if (px > 100 || py > 100) return null;
            LastOk = DateTime.Now;
            return new MapPos(px, py);
        }
    }
}
