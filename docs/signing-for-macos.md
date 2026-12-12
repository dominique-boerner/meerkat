# Signing for macOS

macOS opens a download without a warning only when two things hold: the app is signed with a
*Developer ID Application* certificate, which Apple issues to members of the Apple Developer Program,
and Apple has notarized it, which means that it looked at the file for malware and knows it from then
on. The workflow *Release: macOS download* does both for a release, on the Macs of GitHub. The author needs no
Mac for it, only the certificate and a key for the notary service of Apple, both as secrets of the
repository.

A build of your own needs none of this: `./build/Publish-MacOS.sh` signs ad hoc when nothing is set.
To keep the keychain from asking after every such build, sign it with a certificate of your own that
Apple issued, see [Building from source](contributing/building.md#on-macos).

## The secrets

| Secret | What it holds |
|---|---|
| `MACOS_CERTIFICATE_P12` | The certificate with its private key as a `.p12` file, in Base64 on one line |
| `MACOS_CERTIFICATE_PASSWORD` | The password of that file |
| `MACOS_NOTARY_KEY_P8` | A key of the App Store Connect API, the `.p8` file as it is, with its first and last line |
| `MACOS_NOTARY_KEY_ID` | The ID of that key, ten characters |
| `MACOS_NOTARY_ISSUER_ID` | The ID of who issued it, a UUID |

A workflow of a pull request from a fork does not get them. Whoever may push to this repository can
write a workflow that uses them.

## Creating them

Do this on your own computer, in an empty folder outside the repository. OpenSSL comes with Git for
Windows; use Git Bash there.

1. Create the private key and the request for the certificate. Apple asks for RSA with 2048 bits and
   takes the name from the account, not from the request. `MSYS_NO_PATHCONV` keeps Git Bash from
   reading `/CN=` as a path:

   ```sh
   openssl genrsa -out developerid.key 2048
   MSYS_NO_PATHCONV=1 openssl req -new -key developerid.key -out developerid.csr -subj "/CN=Meerkat"
   ```

2. At <https://developer.apple.com/account/resources/certificates/list>, add a certificate of the
   kind *Developer ID Application*, with the profile *G2 Sub-CA*, hand in `developerid.csr` and
   download `developerID_application.cer`. Only the account holder can.

3. Pack the certificate and the key into one file. OpenSSL asks for a password for it. The three
   options at the end choose the older format, which the keychain of macOS reads for certain:

   ```sh
   openssl x509 -inform DER -in developerID_application.cer -out developerid.pem
   openssl pkcs12 -export -inkey developerid.key -in developerid.pem -out developerid.p12 -certpbe PBE-SHA1-3DES -keypbe PBE-SHA1-3DES -macalg sha1
   base64 -w0 developerid.p12 > developerid.p12.b64
   ```

4. At <https://appstoreconnect.apple.com/access/integrations/api>, under *Team Keys*, create a key
   with the access *Developer* and download it. It can be downloaded once. The page shows the ID of
   the key and, above the list, the issuer ID.

5. Hand all five to the repository (*Settings*, *Secrets and variables*, *Actions*), or with the
   GitHub CLI, which asks for the value where none is piped in:

   ```sh
   gh secret set MACOS_CERTIFICATE_P12 < developerid.p12.b64
   gh secret set MACOS_CERTIFICATE_PASSWORD
   gh secret set MACOS_NOTARY_KEY_P8 < AuthKey_XXXXXXXXXX.p8
   gh secret set MACOS_NOTARY_KEY_ID
   gh secret set MACOS_NOTARY_ISSUER_ID
   ```

6. Keep `developerid.key`, `developerid.p12` with its password and the `.p8` file where you keep
   passwords, and delete the folder.

## Trying it

Start the workflow *Release: macOS download* by hand, on `main` or on a branch of this repository. It builds,
signs and notarizes as a release does and keeps the two disk images with the run for three days.
Nothing is published. Do this after the secrets changed, and before a release when the last one was
long ago.

## When something runs out or gets out

- The certificate is valid for five years. What was signed and notarized while it was valid keeps
  opening afterwards; only a new release needs a new certificate. Create it as above and replace the
  two secrets of the certificate.
- The key of the App Store Connect API does not run out. If it got out, revoke it on the page it was
  created on and create a new one: with it somebody can have files notarized, not sign them.
- If the certificate with its key got out, revoke it on the page of the certificates. This is the
  last resort: macOS then refuses every version that was signed with it, also those already
  installed, so a new release with a new certificate has to follow at once.
- Apple notarizes nothing while a new agreement waits to be accepted in the account. The step
  *Publish, sign and notarize* then fails with what Apple answered.
