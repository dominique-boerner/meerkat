# Signing updates

The updater of Meerkat verifies a download against `SHA256SUMS.txt` of its release. Both come from
the same place, so whoever can replace the one can replace the other. A signature with a key only the
maintainer holds closes that: the release workflow signs `SHA256SUMS.txt` into `SHA256SUMS.txt.sig`,
and Meerkat checks it with the public key built into the installed version.

As long as `src/Meerkat.App/Updates/update-signing-keys.pem` holds no key, nothing changes: releases
are not signed and the updater does not ask for a signature.

## Switching it on

Do this on your own computer, outside the repository. OpenSSL comes with Git for Windows.

1. Create the key pair (ECDSA, curve P-256):

   ```sh
   openssl genpkey -algorithm EC -pkeyopt ec_paramgen_curve:P-256 -out meerkat-update.key
   openssl pkey -in meerkat-update.key -pubout -out meerkat-update.pub
   ```

2. Hand the private key to the release workflow as the repository secret `UPDATE_SIGNING_KEY`
   (*Settings*, *Secrets and variables*, *Actions*), or with the GitHub CLI:

   ```sh
   gh secret set UPDATE_SIGNING_KEY --repo dominique-boerner/meerkat < meerkat-update.key
   ```

3. Keep a copy of `meerkat-update.key` somewhere safe and offline, such as in a password manager,
   then delete the file. It must never be committed.

4. Append the content of `meerkat-update.pub` to
   `src/Meerkat.App/Updates/update-signing-keys.pem`, below the comment, and commit it.

5. Release as usual. The workflow signs the checksums and fails if the secret is missing or does not
   belong to the public key.

From then on:

- Installed versions without a key update to that release as before. This one step is not verified.
- Versions that carry the key install only releases with a matching signature. A release published
  by hand needs `SHA256SUMS.txt.sig` too:

  ```sh
  openssl dgst -sha256 -sign meerkat-update.key -out SHA256SUMS.txt.sig SHA256SUMS.txt
  ```

Anybody can check a download with the public key:

```sh
openssl dgst -sha256 -verify meerkat-update.pub -signature SHA256SUMS.txt.sig SHA256SUMS.txt
```

## Changing or losing the key

Installed versions trust only the keys they were built with.

- To change the key, add the new public key to the file and release that version **signed with the
  old key**. Once users have had time to install it, replace the secret and remove the old public key.
- If the private key is lost, no installed version that carries its public key can update itself any
  more. Publish a version with a new key and ask users to install it by hand.
- If the private key leaks, change it as above as soon as possible. Versions that still carry the
  leaked key keep trusting it until they are updated.

## What it does not cover

The signature protects against downloads that were replaced after the release was built, or published
by somebody who has no access to the secret. It does not protect against somebody who can change the
code or the workflow of the repository, as that reaches the secret. A
[tag ruleset](https://docs.github.com/repositories/configuring-branches-and-merges-in-your-repository/managing-rulesets)
and two-factor authentication on the account remain what guards that. The setup that is downloaded by
hand or through winget is not covered either; for that, see *Verifying a download* in the
[README](../README.md#verifying-a-download).
