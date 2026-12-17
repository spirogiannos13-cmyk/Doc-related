# Ambrosia Document Explorer

Εφαρμογή Windows για αναζήτηση και διερεύνηση προσωρινών αποδείξεων και των σχετικών παραστατικών τους στη βάση δεδομένων της Αμβροσίας.

## Τρέχουσα υλοποίηση

Η πρώτη λειτουργική έκδοση περιλαμβάνει SQL Connection Manager:
- Αυτόματος εντοπισμός αρχείων UDL στον φάκελο `C:\ProgramData\Sunsoft\BackOffice`.
- Χειροκίνητη επιλογή αρχείου UDL.
- Αποθήκευση πολλαπλών προφίλ σύνδεσης ανά χρήστη Windows.
- Προστασία αποθηκευμένων κωδικών με Windows DPAPI (CurrentUser).
- Έλεγχο σύνδεσης SQL Server χωρίς εκτέλεση εντολών τροποποίησης δεδομένων.

## Εκτέλεση

Απαιτείται Windows και .NET 8 SDK.

```powershell
dotnet restore .\src\Ambrosia.ConnectionManager\Ambrosia.ConnectionManager.csproj
dotnet run --project .\src\Ambrosia.ConnectionManager\Ambrosia.ConnectionManager.csproj
```

## Ασφάλεια

- Το UDL διαβάζεται τοπικά και δεν αποστέλλεται στο repository.
- Τα προφίλ αποθηκεύονται στο %LOCALAPPDATA%\AmbrosiaDocumentExplorer\connections.json.
- Τα passwords προστατεύονται με DPAPI και είναι διαθέσιμα μόνο στον ίδιο χρήστη Windows και υπολογιστή.
- Συνιστάται ξεχωριστός SQL λογαριασμός με δικαιώματα μόνο ανάγνωσης. Η εφαρμογή δεν εκτελεί DML, αλλά η επιβολή read-only πρόσβασης γίνεται από τα δικαιώματα SQL Server.
- Δεν αποθηκεύονται UDL ή credentials στο Git.

## Επόμενα βήματα

1. Επιβεβαίωση schema και σχέσεων ενεργού αρχείου/ιστορικού.
2. Αναζήτηση προσωρινής απόδειξης με αριθμό παραστατικού.
3. Ανάλυση ειδών, καθαρής αξίας, ΦΠΑ και μεικτής αξίας.
4. Εντοπισμός link παρόχου και σχετικών παραστατικών.
