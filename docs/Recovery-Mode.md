# Recovery mode

Recovery mode lets the internal staff app run on a **recovery copy** of the shop database, restored from a backup, without restarting the app. Use it to check a backup, to rehearse recovery, or to carry on working after the shop database is damaged.

## How it works

1. **Backup & recovery** (System Admin) lists backups of the shop database. *Restore as recovery copy* restores one into a new database named `PawsNClaws_Recovery_<date>_<time>_<id>`. The shop database is not touched.
2. The **Review recovery copy** page shows when the backup finished, whether its schema matches this app, whether your System Admin sign-in exists in it, and row counts for products, retail sales and grooming appointments.
3. **Switch to recovery copy** (type the copy's name to confirm) makes the app use that database from the next request. No restart is needed. The choice is saved in the *recovery selection file* so a restart keeps it.
4. **Return to shop database** (type the shop database name to confirm) deletes the file and returns the app to the shop database. No restart is needed.

While a copy is active, every staff page shows a *Recovery mode* banner and the header shows *Website sync paused (recovery mode)*.

## What happens to data

| Period | Recorded in | Visible on the copy | Visible after returning |
| --- | --- | --- | --- |
| Before the backup was taken | Both databases | Yes | Yes |
| After the backup, before the switch | Shop database only | No | Yes |
| While the copy is active | The copy only | Yes | No |

Nothing merges the two databases. Changes made while a copy is active stay in that copy. Take a backup from the Backups page before returning if staff entered data, then decide how to bring it across.

Evidence files for stock-outs are stored outside the database and are not part of a backup or a copy.

## Website sync

The sync worker pauses while the selection file exists, so website orders and bookings are not written into the wrong database. Submissions made on the website during the pause wait in the cloud database and import after you return. If you keep a copy as the live database, review website orders and bookings first.

## Configuration

Set the same absolute path for the staff app and the sync worker (`appsettings.json`, or the environment variable `Recovery__SelectionPath`):

```json
"Recovery": { "SelectionPath": "C:\\PawsNClaws\\data\\recovery-selection.json" }
```

- Keep the file outside the app folder so a redeploy does not delete it.
- The staff app's identity must be able to create, write and delete the file. The worker's account must be able to read it.
- If the worker has no path configured, it logs a warning at startup and will not pause.
- Run one instance of the staff app. Each instance keeps its own current setting.

## Troubleshooting

| Symptom | Cause and fix |
| --- | --- |
| Banner is showing and nobody switched | The selection file exists (the app starts on it). Review the active copy and use *Return to shop database*. |
| *Could not update the recovery selection file* | The app cannot write or delete the file. Fix folder permissions. As a last resort stop the app, delete the file, and start it. |
| Older backups are missing | Backups of both the shop database and the active database are listed. If a backup is still missing, SQL Server's history was cleaned up, or the SQL login cannot read `msdb`. |
| Review page says *Schema matches: No* | The copy was made with a different version of the app. Restore a newer backup or update the app, then restore again. |
| *Your System Admin sign-in matches the copy: No* | The backup predates your account or password change. Restore a later backup. |
| Staff are asked to sign in again after switching | Normal if the copy's security stamps differ. Sign in again. |
| The dashboard shows old numbers for a few seconds | It caches for 15 seconds. |

## After you finish

Recovery copies contain customer and payroll data. Drop copies you no longer need in SQL Server Management Studio.
