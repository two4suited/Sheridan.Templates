import { useEffect, useState } from 'react';

interface WeatherForecast {
  date: string;
  temperatureC: number;
  temperatureF: number;
  summary: string | null;
}

export default function App() {
  const [forecasts, setForecasts] = useState<WeatherForecast[]>();
  const [error, setError] = useState<string>();

  useEffect(() => {
    const abort = new AbortController();

    async function load() {
      try {
        const response = await fetch('/api/weatherforecast', { signal: abort.signal });
        if (!response.ok) {
          throw new Error(`The API answered ${response.status}.`);
        }
        setForecasts(await response.json());
      } catch (e) {
        if (!abort.signal.aborted) {
          setError(e instanceof Error ? e.message : String(e));
        }
      }
    }

    void load();
    return () => abort.abort();
  }, []);

  return (
    <main>
      <h1>Weather</h1>
      <p>This data comes from the API.</p>
      {error ? (
        <p role="alert">Could not load the forecast. {error}</p>
      ) : !forecasts ? (
        <p>Loading...</p>
      ) : (
        <table>
          <thead>
            <tr>
              <th>Date</th>
              <th>Temp. (C)</th>
              <th>Temp. (F)</th>
              <th>Summary</th>
            </tr>
          </thead>
          <tbody>
            {forecasts.map((forecast) => (
              <tr key={forecast.date}>
                <td>{forecast.date}</td>
                <td>{forecast.temperatureC}</td>
                <td>{forecast.temperatureF}</td>
                <td>{forecast.summary}</td>
              </tr>
            ))}
          </tbody>
        </table>
      )}
    </main>
  );
}
