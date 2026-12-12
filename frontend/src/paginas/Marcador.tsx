/** Pantalla pendiente: la implementa la tarea indicada (A-07 a A-11). */
export function Marcador({ titulo, tarea }: { titulo: string; tarea: string }) {
  return (
    <section>
      <h1 className="text-lg font-semibold">{titulo}</h1>
      <p className="mt-2 text-sm text-muted-foreground">Próximamente ({tarea}).</p>
    </section>
  )
}
