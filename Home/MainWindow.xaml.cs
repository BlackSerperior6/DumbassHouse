using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace SmartHomeSimulator
{
    public partial class MainWindow : Window
    {
        double pidIntegral = 0;
        double pidPrevError = 0;
        const int CELL = 15;
        const int COLS = 10;
        const int ROWS = 15;

        double[,] cells = new double[ROWS, COLS];

        DispatcherTimer timer;
        double heaterPower = 0;
        double integral = 0;

        List<(int, int)> walls = new();
        List<(int, int)> doors = new();
        List<(int, int)> windows = new();
        List<(int, int)> heaters = new();
        List<(int, int)> aircons = new();
        List<(int, int)> sensors = new();

        List<double> tempHistory = new();
        List<double> powerHistory = new();
        public class Room
        {
            public int rows, cols;
            public double[,] cells;
            public bool[,] IsWallCell;
            public int heaterX, heaterY;
            public double heaterPower;

            public Room(int cols, int rows, string name)
            {
                this.cols = cols;
                this.rows = rows;
                cells = new double[rows, cols];

                IsWallCell = new bool[rows, cols];
                heaterPower = 0;
                heaterX = cols / 2;
                heaterY = rows / 2;

                for (int i = 0; i < rows; i++)
                {
                    for (int j = 0; j < cols; j++)
                    {
                        if (i == 0 || i == rows - 1 || j == 0 || j == cols - 1)
                            IsWallCell[i, j] = true;
                    }
                }
            }
        }
        public MainWindow()
        {
            InitializeComponent();

            RoomCanvas.MouseLeftButtonDown += RoomClick;

            TargetSlider.ValueChanged += (s, e) => TargetValueLabel.Content = TargetSlider.Value.ToString("F1");
            OutsideSlider.ValueChanged += (s, e) => OutsideValueLabel.Content = OutsideSlider.Value.ToString("F1");
            TimeSlider.ValueChanged += (s, e) => TimeValueLabel.Content = TimeSlider.Value.ToString("F1");

            PowerSlider.ValueChanged += (s, e) =>
            {
                if (ManualRadio.IsChecked == true)
                    PowerSlider.Value = Math.Clamp(PowerSlider.Value, 0, 100);
            };
            for (int i = 0; i < ROWS; i++)
            {
                for (int j = 0; j < COLS; j++)
                {
                    if (i == 0 || i == ROWS - 1 || j == 0 || j == COLS - 1)
                    {
                        if (!walls.Contains((j, i)))  
                            walls.Add((j, i));
                    }
                }
            }
            DrawRoom();

            timer = new DispatcherTimer();
            timer.Interval = TimeSpan.FromMilliseconds(16);
            timer.Tick += UpdateSimulation;
            timer.Start();
        }

        double SensorTemperature()
        {
            if (sensors.Count == 0) 
                return AverageTemp();

            double minTemp = double.MaxValue;

            foreach (var s in sensors)
                minTemp = Math.Min(minTemp, cells[s.Item2, s.Item1]);

            return minTemp;
        }

        double AverageTemp()
        {
            double sum = 0;
            for (int i = 0; i < ROWS; i++)
                for (int j = 0; j < COLS; j++)
                    sum += cells[i, j];
            return sum / (ROWS * COLS);
        }
        double PIDController(double currentTemp, double targetTemp, double dt)
        {
            double kp = 2.0;   
            double ki = 0.05;  
            double kd = 0.8;   

            double error = targetTemp - currentTemp;
            pidIntegral += error * dt;
            double derivative = (error - pidPrevError) / dt;

            pidPrevError = error;

            double output = kp * error + ki * pidIntegral + kd * derivative;
            return Math.Clamp(output, 0, 100); 
        }
        Color TempToColor(double temp)
        {
            double normalized = Math.Clamp((temp + 30) / 70, 0, 1);
            byte r, g, b;
            if (normalized < 0.5)
            {
                double t = normalized * 2;
                r = (byte)(100 + 155 * t);
                g = (byte)(150 + 105 * t);
                b = 255;
            }
            else
            {
                double t = (normalized - 0.5) * 2;
                r = 255;
                g = (byte)(255 - 155 * t);
                b = (byte)(255 - 200 * t);
            }
            return Color.FromRgb(r, g, b);
        }

        void RoomClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            var pos = e.GetPosition(RoomCanvas);
            int x = (int)(pos.X / CELL);
            int y = (int)(pos.Y / CELL);
            if (x < 0 || y < 0 || x >= COLS || y >= ROWS) return;

            if (AddWallRadio.IsChecked == true) walls.Add((x, y));
            else if (AddDoorRadio.IsChecked == true) doors.Add((x, y));
            else if (AddWindowRadio.IsChecked == true) windows.Add((x, y));
            else if (AddHeaterRadio.IsChecked == true) heaters.Add((x, y));
            else if (AddACRadio.IsChecked == true) aircons.Add((x, y));
            else if (AddSensorRadio.IsChecked == true) sensors.Add((x, y));
            else if (DeleteObjectRadio.IsChecked == true)
            {
                walls.RemoveAll(o => o == (x, y));
                doors.RemoveAll(o => o == (x, y));
                windows.RemoveAll(o => o == (x, y));
                heaters.RemoveAll(o => o == (x, y));
                aircons.RemoveAll(o => o == (x, y));
                sensors.RemoveAll(o => o == (x, y));
            }

            DrawRoom();
        }

        bool IsWall(int x, int y) => walls.Exists(w => w.Item1 == x && w.Item2 == y);

        void UpdateController(double dt)
        {
            double temp = SensorTemperature();
            double target = TargetSlider.Value;

            if (RelayRadio.IsChecked == true)
                heaterPower = temp < target - 1 ? 100 : temp > target + 1 ? 0 : heaterPower;
            else if (PRadio.IsChecked == true)
                heaterPower = Math.Clamp((target - temp) * 40, 0, 100);
            else if (PIRadio.IsChecked == true)
            {
                double error = target - temp;
                integral += error * dt;
                integral = Math.Clamp(integral, -100, 100);
                heaterPower = Math.Clamp((error * 1.5 + integral * 0.08) * 20, 0, 100);
            }
            else if (PIDRadio.IsChecked == true)
            {
                heaterPower = PIDController(SensorTemperature(), TargetSlider.Value, dt);
            }
        }

        void UpdateRoom(double dt)
        {
            double outside = OutsideSlider.Value;
            double[,] newCells = (double[,])cells.Clone();

            for (int i = 0; i < ROWS; i++)
                for (int j = 0; j < COLS; j++)
                {
                    double current = cells[i, j];

                    if (IsWall(j, i))
                    {
                        current += (OutsideSlider.Value - current) * 0.2 * dt;
                        newCells[i, j] = current;
                        continue; 
                    }

                    foreach (var h in heaters)
                    {
                        double dx = j - h.Item1;
                        double dy = i - h.Item2;
                        double dist = Math.Sqrt(dx * dx + dy * dy);
                        if (dist <= 10) current += 5 * (heaterPower / 100) * dt * (1 - dist / 10);
                    }

                    foreach (var ac in aircons)
                    {
                        double dx = j - ac.Item1;
                        double dy = i - ac.Item2;
                        double dist = Math.Sqrt(dx * dx + dy * dy);
                        if (dist <= 8)
                        {
                            double effect = 4 * dt * (1 - dist / 8) * ((bool) ACDisabledRadio.IsChecked ? 0 : 1);
                            current += ACCoolRadio.IsChecked == true ? -effect : effect;
                        }
                    }

                    foreach (var w in windows)
                        if (Math.Abs(j - w.Item1) < 2 && Math.Abs(i - w.Item2) < 2)
                            current += (outside - current) * 0.6 * dt;

                    foreach (var d in doors)
                    {
                        double dist = Math.Sqrt((j - d.Item1) * (j - d.Item1) + (i - d.Item2) * (i - d.Item2));
                        if (dist <= 5) current += (outside - current) * 0.6 * dt * (1 - dist / 5);
                    }

                    
                    List<double> n = new();
                    if (i > 0) n.Add(cells[i - 1, j]);
                    if (i < ROWS - 1) n.Add(cells[i + 1, j]);
                    if (j > 0) n.Add(cells[i, j - 1]);
                    if (j < COLS - 1) n.Add(cells[i, j + 1]);
                    if (n.Count > 0)
                    {
                        double avg = 0; foreach (var v in n) avg += v;
                        avg /= n.Count;
                        current += (avg - current) * 0.15 * dt;
                    }

                    newCells[i, j] = Math.Clamp(current, -30, 40);
                }

            cells = newCells;
        }

        void DrawRoom()
        {
            RoomCanvas.Children.Clear();

            for (int i = 0; i < ROWS; i++)
                for (int j = 0; j < COLS; j++)
                {
                    Rectangle rect = new Rectangle
                    {
                        Width = CELL,
                        Height = CELL,
                        Fill = new SolidColorBrush(TempToColor(cells[i, j])),
                        Stroke = Brushes.Gray
                    };
                    Canvas.SetLeft(rect, j * CELL);
                    Canvas.SetTop(rect, i * CELL);
                    RoomCanvas.Children.Add(rect);
                }

            foreach (var w in walls) AddRect(w.Item1, w.Item2, Brushes.Black);
            foreach (var d in doors) AddRect(d.Item1, d.Item2, Brushes.Brown);
            foreach (var w in windows) AddRect(w.Item1, w.Item2, Brushes.LightBlue);
            foreach (var h in heaters) AddRect(h.Item1, h.Item2, Brushes.Red);
            foreach (var ac in aircons) AddRect(ac.Item1, ac.Item2, Brushes.Blue);

            foreach (var s in sensors)
            {
                Ellipse el = new Ellipse { Width = 10, Height = 10, Fill = Brushes.Green };
                Canvas.SetLeft(el, s.Item1 * CELL + 3);
                Canvas.SetTop(el, s.Item2 * CELL + 3);
                RoomCanvas.Children.Add(el);
            }
        }

        void AddRect(int x, int y, Brush color)
        {
            Rectangle r = new Rectangle { Width = CELL, Height = CELL, Fill = color };
            Canvas.SetLeft(r, x * CELL);
            Canvas.SetTop(r, y * CELL);
            RoomCanvas.Children.Add(r);
        }

        void DrawGraphs(double temp)
{
    try
    {
        TempGraphCanvas.Children.Clear();
        PowerGraphCanvas.Children.Clear();

        tempHistory.Add(temp);
        powerHistory.Add(heaterPower);

        int maxPoints = 300;
        int start = Math.Max(0, tempHistory.Count - maxPoints);

        double w = TempGraphCanvas.ActualWidth;
        double h = TempGraphCanvas.ActualHeight;
        if (w == 0 || h == 0) return;

        // ось X (время)
        Line xAxis = new Line { X1 = 0, X2 = w, Y1 = h - 20, Y2 = h - 20, Stroke = Brushes.Black, StrokeThickness = 1 };
        TempGraphCanvas.Children.Add(xAxis);

        // ось Y (температура)
        Line yAxis = new Line { X1 = 30, X2 = 30, Y1 = 0, Y2 = h, Stroke = Brushes.Black, StrokeThickness = 1 };
        TempGraphCanvas.Children.Add(yAxis);

        // подписи Y
        for (int i = -30; i <= 40; i += 10)
        {
            double y = h - ((i + 30) / 70) * (h - 40) - 20;
            Line mark = new Line { X1 = 25, X2 = 30, Y1 = y, Y2 = y, Stroke = Brushes.Black, StrokeThickness = 1 };
            TempGraphCanvas.Children.Add(mark);

            TextBlock label = new TextBlock { Text = i.ToString(), FontSize = 10 };
            Canvas.SetLeft(label, 0);
            Canvas.SetTop(label, y - 8);
            TempGraphCanvas.Children.Add(label);
        }

        // линия температуры
        Polyline tLine = new Polyline { Stroke = Brushes.Red, StrokeThickness = 2 };
        for (int i = start; i < tempHistory.Count; i++)
        {
            double x = 30 + (i - start) * (w - 40) / maxPoints;
            double y = h - ((tempHistory[i] + 30) / 70) * (h - 40) - 20;
            tLine.Points.Add(new Point(x, y));
        }
        TempGraphCanvas.Children.Add(tLine);

        // целевая температура
        double targetY = h - ((TargetSlider.Value + 30) / 70) * (h - 40) - 20;
        Line targetLine = new Line { X1 = 30, X2 = w, Y1 = targetY, Y2 = targetY, Stroke = Brushes.Green, StrokeThickness = 2, StrokeDashArray = new DoubleCollection { 4, 2 } };
        TempGraphCanvas.Children.Add(targetLine);

        // === График мощности обогревателя ===
        w = PowerGraphCanvas.ActualWidth;
        h = PowerGraphCanvas.ActualHeight;
        if (w == 0 || h == 0) return;

        // ось X (время)
        xAxis = new Line { X1 = 0, X2 = w, Y1 = h - 20, Y2 = h - 20, Stroke = Brushes.Black, StrokeThickness = 1 };
        PowerGraphCanvas.Children.Add(xAxis);

        // ось Y (мощность 0-100%)
        yAxis = new Line { X1 = 30, X2 = 30, Y1 = 0, Y2 = h, Stroke = Brushes.Black, StrokeThickness = 1 };
        PowerGraphCanvas.Children.Add(yAxis);

        // подписи Y
        for (int i = 0; i <= 100; i += 20)
        {
            double y = h - i / 100.0 * (h - 40) - 20;
            Line mark = new Line { X1 = 25, X2 = 30, Y1 = y, Y2 = y, Stroke = Brushes.Black, StrokeThickness = 1 };
            PowerGraphCanvas.Children.Add(mark);

            TextBlock label = new TextBlock { Text = i.ToString(), FontSize = 10 };
            Canvas.SetLeft(label, 0);
            Canvas.SetTop(label, y - 8);
            PowerGraphCanvas.Children.Add(label);
        }

        // линия мощности
        Polyline pLine = new Polyline { Stroke = Brushes.Red, StrokeThickness = 2 };
        for (int i = start; i < powerHistory.Count; i++)
        {
            double x = 30 + (i - start) * (w - 40) / maxPoints;
            double y = h - (powerHistory[i] / 100) * (h - 40) - 20;
            pLine.Points.Add(new Point(x, y));
        }
        PowerGraphCanvas.Children.Add(pLine);

    }
    catch { }
}

        void UpdateSimulation(object sender, EventArgs e)
        {
            try
            {
                double dt = (1.0 / 60.0) * TimeSlider.Value;

                if (ManualRadio.IsChecked == true)
                    heaterPower = HeaterButton.IsChecked == true ? PowerSlider.Value : 0;
                else
                    UpdateController(dt);

                UpdateRoom(dt);
                DrawRoom();

                double sensorTemp = SensorTemperature();

                TempLabel.Content = $"Средняя темп.: {AverageTemp():F1}°C";
                SensorLabel.Content = $"Датчик (худший): {sensorTemp:F1}°C";
                PowerLabel.Content = $"Мощность: {heaterPower:F1}%";

                DrawGraphs(sensorTemp);
            }
            catch (Exception ex)
            {
                Console.WriteLine(ex.Message);
            }
        }
    }
}