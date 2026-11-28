namespace Asocia.Core.Members;

// Un registro del CSV: numero de linea donde empieza (1 = cabecera)
// y campos ya sin comillas de escape.
public sealed record CsvRecord(int LineNumber, string[] Fields);
