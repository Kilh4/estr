using System.Globalization;
using System.Numerics;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Security.Cryptography.Xml;
using System.Text;
using System.Xml;
using Estr.Testing;

namespace Estr.UnitTests.Spikes;

/// <summary>
/// Phase 0 ZATCA spike (docs/adr/ADR-zatca-egs-units.md). It proves, on this machine's .NET, that we reproduce byte
/// for byte what ZATCA's SDK 3.0.8 produced for golden/zatca/sdk-spike-3.0.8. This is evidence for the design, not
/// the production signer: that one is built in the ZATCA slice and checked against the current SDK.
/// The files hold the SDK's public sample certificate only. No private key is in the repository.
/// </summary>
public sealed class ZatcaSdkSpikeTests
{
    private const string Secp256k1Oid = "1.3.132.0.10";
    private const string RecordedInvoiceHash = "jmFWKdK9aACrTApXm5Jc2pR6yQZ1T6HCAVBXuOTAi/M=";
    private const string FirstInvoicePih = "NWZlY2ViNjZmZmM4NmYzOGQ5NTI3ODZjNmQ2OTZjNzljMmRiYzIzOWRkNGU5MWI0NjcyOWQ3M2EyN2ZiNTdlOQ==";

    // The SDK hashes SignedProperties as this exact text, not as canonical XML: xades declared on the root,
    // ds declared again on every ds element, a self-closing DigestMethod, LF line ends and this indentation.
    private static readonly (int Indent, string Text)[] SignedPropertiesTemplate =
    [
        (0, "<xades:SignedProperties xmlns:xades=\"http://uri.etsi.org/01903/v1.3.2#\" Id=\"xadesSignedProperties\">"),
        (36, "<xades:SignedSignatureProperties>"),
        (40, "<xades:SigningTime>{0}</xades:SigningTime>"),
        (40, "<xades:SigningCertificate>"),
        (44, "<xades:Cert>"),
        (48, "<xades:CertDigest>"),
        (52, "<ds:DigestMethod xmlns:ds=\"http://www.w3.org/2000/09/xmldsig#\" Algorithm=\"http://www.w3.org/2001/04/xmlenc#sha256\"/>"),
        (52, "<ds:DigestValue xmlns:ds=\"http://www.w3.org/2000/09/xmldsig#\">{1}</ds:DigestValue>"),
        (48, "</xades:CertDigest>"),
        (48, "<xades:IssuerSerial>"),
        (52, "<ds:X509IssuerName xmlns:ds=\"http://www.w3.org/2000/09/xmldsig#\">{2}</ds:X509IssuerName>"),
        (52, "<ds:X509SerialNumber xmlns:ds=\"http://www.w3.org/2000/09/xmldsig#\">{3}</ds:X509SerialNumber>"),
        (48, "</xades:IssuerSerial>"),
        (44, "</xades:Cert>"),
        (40, "</xades:SigningCertificate>"),
        (36, "</xades:SignedSignatureProperties>"),
        (32, "</xades:SignedProperties>"),
    ];

    private static string Folder => Path.Combine(RepoPaths.Root, "golden", "zatca", "sdk-spike-3.0.8");

    [Fact]
    public void Secp256k1_keys_sign_and_verify_on_this_machine()
    {
        using var key = ECDsa.Create(ECCurve.CreateFromValue(Secp256k1Oid));
        var hash = SHA256.HashData("ESTR"u8);

        var signature = key.SignData(hash, HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence);

        Assert.True(key.VerifyData(hash, signature, HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence));
        hash[0] ^= 1;
        Assert.False(key.VerifyData(hash, signature, HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence));

        using var publicOnly = ECDsa.Create();
        publicOnly.ImportSubjectPublicKeyInfo(key.ExportSubjectPublicKeyInfo(), out _);
        Assert.Equal(Secp256k1Oid, publicOnly.ExportParameters(false).Curve.Oid.Value);
    }

    [Theory]
    [InlineData("simplified-1.xml")]
    [InlineData("simplified-1.signed.xml")]
    public void Invoice_hash_matches_the_sdk_before_and_after_signing(string file)
    {
        Assert.Equal(RecordedInvoiceHash, Convert.ToBase64String(InvoiceHash(Load(file))));
    }

    [Fact]
    public void The_sdk_signature_verifies_over_the_raw_invoice_hash()
    {
        var doc = Load("simplified-1.signed.xml");
        using var cert = Certificate(doc);
        using var key = cert.GetECDsaPublicKey() ?? throw new InvalidOperationException("no EC key");
        var signature = Convert.FromBase64String(Text(doc, "//ds:SignatureValue"));
        var hash = InvoiceHash(Load("simplified-1.signed.xml"));

        Assert.Equal(Secp256k1Oid, key.ExportParameters(false).Curve.Oid.Value);
        Assert.True(key.VerifyData(hash, signature, HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence));
        hash[^1] ^= 1;
        Assert.False(key.VerifyData(hash, signature, HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence));
    }

    [Fact]
    public void Certificate_digest_and_signed_properties_digest_match_the_sdk()
    {
        var doc = Load("simplified-1.signed.xml");
        using var cert = Certificate(doc);
        var certDigest = Base64OfHex(Encoding.ASCII.GetBytes(Text(doc, "//ds:X509Certificate")));
        var issuer = cert.IssuerName.Name;
        var serial = new BigInteger(cert.SerialNumberBytes.Span, isUnsigned: true, isBigEndian: true).ToString(CultureInfo.InvariantCulture);

        Assert.Equal(Text(doc, "//xades:CertDigest/ds:DigestValue"), certDigest);
        Assert.Equal(Text(doc, "//ds:X509IssuerName"), issuer);
        Assert.Equal(Text(doc, "//ds:X509SerialNumber"), serial);

        var properties = string.Format(
            CultureInfo.InvariantCulture,
            string.Join('\n', SignedPropertiesTemplate.Select(l => new string(' ', l.Indent) + l.Text)),
            Text(doc, "//xades:SigningTime"),
            certDigest,
            issuer,
            serial);

        Assert.Equal(
            Text(doc, "//ds:Reference[@URI='#xadesSignedProperties']/ds:DigestValue"),
            Base64OfHex(Encoding.UTF8.GetBytes(properties)));
    }

    [Fact]
    public void First_invoice_pih_is_base64_of_the_hex_text_of_sha256_of_zero()
    {
        Assert.Equal(FirstInvoicePih, Base64OfHex("0"u8.ToArray()));
        Assert.Equal(FirstInvoicePih, Text(Load("simplified-1.xml"), "//cac:AdditionalDocumentReference[cbc:ID='PIH']//cbc:EmbeddedDocumentBinaryObject"));
    }

    [Fact]
    public void Qr_tags_one_to_six_carry_the_invoice_and_sdk_3_0_8_puts_key_r_and_s_in_seven_to_nine()
    {
        var doc = Load("simplified-1.signed.xml");
        var tags = Tlv(Convert.FromBase64String(Text(doc, "//cac:AdditionalDocumentReference[cbc:ID='QR']//cbc:EmbeddedDocumentBinaryObject")));
        string Utf8(int tag) => Encoding.UTF8.GetString(tags[tag]);

        Assert.Equal("Spike Test Seller", Utf8(1));
        Assert.Equal("312345678900003", Utf8(2));
        Assert.Equal("2026-11-17T10:30:00Z", Utf8(3));
        Assert.Equal("115.00", Utf8(4));
        Assert.Equal("15.00", Utf8(5));
        Assert.Equal(RecordedInvoiceHash, Utf8(6));

        // Observed in this older SDK and enforced by its validator. The published guideline puts the signature in 7,
        // the key in 8 and the certificate's signature in 9. The target layout waits for the current SDK.
        using var cert = Certificate(doc);
        using var key = cert.GetECDsaPublicKey() ?? throw new InvalidOperationException("no EC key");
        var der = Convert.FromBase64String(Text(doc, "//ds:SignatureValue"));
        var (r, s) = DerIntegers(der);
        Assert.Equal(key.ExportSubjectPublicKeyInfo(), tags[7]);
        Assert.Equal(r, tags[8]);
        Assert.Equal(s, tags[9]);
    }

    private static XmlDocument Load(string name)
    {
        var doc = new XmlDocument { PreserveWhitespace = true, XmlResolver = null };
        var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
        using var reader = XmlReader.Create(Path.Combine(Folder, name), settings);
        doc.Load(reader);
        return doc;
    }

    private static XmlNamespaceManager Names(XmlDocument doc)
    {
        var ns = new XmlNamespaceManager(doc.NameTable);
        ns.AddNamespace("inv", "urn:oasis:names:specification:ubl:schema:xsd:Invoice-2");
        ns.AddNamespace("cac", "urn:oasis:names:specification:ubl:schema:xsd:CommonAggregateComponents-2");
        ns.AddNamespace("cbc", "urn:oasis:names:specification:ubl:schema:xsd:CommonBasicComponents-2");
        ns.AddNamespace("ext", "urn:oasis:names:specification:ubl:schema:xsd:CommonExtensionComponents-2");
        ns.AddNamespace("ds", "http://www.w3.org/2000/09/xmldsig#");
        ns.AddNamespace("xades", "http://uri.etsi.org/01903/v1.3.2#");
        return ns;
    }

    private static string Text(XmlDocument doc, string xpath) =>
        (doc.SelectSingleNode(xpath, Names(doc)) ?? throw new InvalidOperationException("missing " + xpath)).InnerText.Trim();

    private static X509Certificate2 Certificate(XmlDocument doc) =>
        X509CertificateLoader.LoadCertificate(Convert.FromBase64String(Text(doc, "//ds:X509Certificate")));

    /// <summary>SHA-256 of the inclusive C14N of the invoice without UBLExtensions, cac:Signature and the QR reference.</summary>
    private static byte[] InvoiceHash(XmlDocument doc)
    {
        var ns = Names(doc);
        foreach (var xpath in new[] { "/inv:Invoice/ext:UBLExtensions", "/inv:Invoice/cac:Signature", "/inv:Invoice/cac:AdditionalDocumentReference[cbc:ID='QR']" })
        {
            if (doc.SelectSingleNode(xpath, ns) is { ParentNode: { } parent } node)
            {
                parent.RemoveChild(node);
            }
        }

        var c14n = new XmlDsigC14NTransform(includeComments: false);
        c14n.LoadInput(doc);
        using var stream = (Stream)c14n.GetOutput(typeof(Stream));
        return SHA256.HashData(stream);
    }

    private static string Base64OfHex(byte[] data) =>
        Convert.ToBase64String(Encoding.ASCII.GetBytes(Convert.ToHexStringLower(SHA256.HashData(data))));

    private static Dictionary<int, byte[]> Tlv(byte[] data)
    {
        var tags = new Dictionary<int, byte[]>();
        for (var i = 0; i < data.Length; i += 2 + data[i + 1])
        {
            tags[data[i]] = data[(i + 2)..(i + 2 + data[i + 1])];
        }

        return tags;
    }

    private static (byte[] R, byte[] S) DerIntegers(byte[] der)
    {
        var rLength = der[3];
        var r = der[4..(4 + rLength)];
        var sLength = der[5 + rLength];
        var s = der[(6 + rLength)..(6 + rLength + sLength)];
        return (r, s);
    }
}
