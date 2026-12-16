using Sample;

var db = Database.Open();

await Bench.Run(db);
