namespace AgroForm.Business.Contracts
{
    public class OperacionIdempotenteDto
    {
        public int Id { get; set; }
        public string ClaveIdempotencia { get; set; } = string.Empty;
        public string Tipo { get; set; } = string.Empty;
        public int? IdResultado { get; set; }
        public DateTime Fecha { get; set; }
    }

    public class IdempotenciaResultado<T>
    {
        public bool YaSincronizada { get; set; }
        public T Data { get; set; } = default!;
        public int? IdResultado { get; set; }
    }
}
